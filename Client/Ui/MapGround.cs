using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AionDPS.Aion2.Protocol;
using AionDPS.Update;

namespace AionDPS.Ui;

/// <summary>
/// The ground of the replay map: the game's own map picture of a zone, cut out around a place and enlarged so far that the small picture has to be smoothed, with the walkable part bright and a
/// light rim around it. Keeps the tiles it needed; one per replay.
/// </summary>
internal sealed class MapGround
{
    /// <summary>The mask is this bright at the edge of the walkable part.</summary>
    private const double Edge = 122;

    private sealed record Tile(byte[] Colors, byte[] Mask, int Size, int MaskSize);

    private readonly Dictionary<(int, int), Tile?> _tiles = new();

    public MapGround(Aion2MapInfo map) => Map = map;

    public Aion2MapInfo Map { get; }

    private Tile? TileAt(int column, int row)
    {
        if (!_tiles.TryGetValue((column, row), out Tile? tile))
        {
            _tiles[(column, row)] = tile = Read(column, row);
        }

        return tile;
    }

    private Tile? Read(int column, int row)
    {
        try
        {
            string picture = AssetStore.Path("aion2", "maps", Map.Key, $"{column}_{row}.jpg"), mask = AssetStore.Path("aion2", "maps", Map.Key, $"{column}_{row}_a.png");
            if (!File.Exists(picture) || !File.Exists(mask))
            {
                return null;
            }

            static byte[] Pixels(string path, PixelFormat format, int bytes, out int size)
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(path);
                image.EndInit();
                var plain = new FormatConvertedBitmap(image, format, null, 0);
                size = plain.PixelWidth;
                var data = new byte[size * plain.PixelHeight * bytes];
                plain.CopyPixels(data, size * bytes, 0);
                return data;
            }

            byte[] colors = Pixels(picture, PixelFormats.Bgr24, 3, out int wide), walk = Pixels(mask, PixelFormats.Gray8, 1, out int small);
            return new Tile(colors, walk, wide, small);
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException or UriFormatException)
        {
            return null;
        }
    }

    /// <summary>The walkable part around a place (map pixels), as far as it hangs together within <paramref name="reach"/>: left, top, right, bottom; null when it is larger or the place lies outside.</summary>
    public (double Left, double Top, double Right, double Bottom)? Arena(double x, double y, double reach)
    {
        const int step = 2;
        int half = (int)(reach / step), side = 2 * half + 1;
        var seen = new bool[side * side];
        bool Walk(int i, int j)
        {
            double px = x + (i - half) * step, py = y + (j - half) * step;
            int column = (int)Math.Floor(px / Map.Tile), row = (int)Math.Floor(py / Map.Tile);
            if (TileAt(column, row) is not { } tile)
            {
                return false;
            }

            int mx = Math.Clamp((int)((px - column * Map.Tile) * tile.MaskSize / Map.Tile), 0, tile.MaskSize - 1), my = Math.Clamp((int)((py - row * Map.Tile) * tile.MaskSize / Map.Tile), 0, tile.MaskSize - 1);
            return tile.Mask[my * tile.MaskSize + mx] > Edge;
        }

        if (!Walk(half, half))
        {
            return null;
        }

        var open = new Stack<(int, int)>();
        open.Push((half, half));
        seen[half * side + half] = true;
        int left = half, right = half, top = half, bottom = half;
        while (open.Count > 0)
        {
            (int i, int j) = open.Pop();
            (left, right, top, bottom) = (Math.Min(left, i), Math.Max(right, i), Math.Min(top, j), Math.Max(bottom, j));
            if (i == 0 || j == 0 || i == side - 1 || j == side - 1)
            {
                return null;
            }

            foreach ((int a, int b) in new[] { (i - 1, j), (i + 1, j), (i, j - 1), (i, j + 1) })
            {
                if (!seen[b * side + a] && Walk(a, b))
                {
                    seen[b * side + a] = true;
                    open.Push((a, b));
                }
            }
        }

        return (x + (left - half) * step, y + (top - half) * step, x + (right - half) * step, y + (bottom - half) * step);
    }

    /// <summary>The weights of a smooth curve through four neighbours (a B-spline), so that a pixel of the map does not show as a square.</summary>
    private static void Weights(double f, double[] w)
    {
        double g = 1 - f;
        w[0] = g * g * g / 6;
        w[1] = (4 - 6 * f * f + 3 * f * f * f) / 6;
        w[2] = (4 - 6 * g * g + 3 * g * g * g) / 6;
        w[3] = f * f * f / 6;
    }

    /// <summary>The picture of a place: <paramref name="x"/>, <paramref name="y"/> (map pixels) at its left upper corner, <paramref name="zoom"/> pixels of the picture for one of the map.</summary>
    public BitmapSource Draw(double x, double y, double zoom, int width, int height, Color ground, Color rim)
    {
        for (int c = (int)Math.Floor((x - 2) / Map.Tile); c <= (x + width / zoom + 2) / Map.Tile; c++)
        {
            for (int r = (int)Math.Floor((y - 2) / Map.Tile); r <= (y + height / zoom + 2) / Map.Tile; r++)
            {
                TileAt(c, r); // read before the rows are drawn side by side
            }
        }

        var data = new byte[width * height * 4];
        Parallel.For(0, height, new ParallelOptions { MaxDegreeOfParallelism = 4 }, row =>
        {
            var wx = new double[4];
            var wy = new double[4];
            for (int column = 0; column < width; column++)
            {
                double px = x + (column + 0.5) / zoom, py = y + (row + 0.5) / zoom;
                int c = (int)Math.Floor(px / Map.Tile), r = (int)Math.Floor(py / Map.Tile), at = (row * width + column) * 4;
                double blue = ground.B, green = ground.G, red = ground.R;
                if (_tiles.GetValueOrDefault((c, r)) is { } tile)
                {
                    double lx = px - c * Map.Tile, ly = py - r * Map.Tile;
                    double Sample(byte[] from, int size, int bytes, int channel)
                    {
                        double u = lx * size / Map.Tile - 0.5, v = ly * size / Map.Tile - 0.5;
                        int iu = (int)Math.Floor(u), iv = (int)Math.Floor(v);
                        Weights(u - iu, wx);
                        Weights(v - iv, wy);
                        double sum = 0;
                        for (int j = 0; j < 4; j++)
                        {
                            int line = Math.Clamp(iv + j - 1, 0, size - 1) * size;
                            double part = 0;
                            for (int i = 0; i < 4; i++)
                            {
                                part += wx[i] * from[(line + Math.Clamp(iu + i - 1, 0, size - 1)) * bytes + channel];
                            }

                            sum += wy[j] * part;
                        }

                        return sum;
                    }

                    double mask = Sample(tile.Mask, tile.MaskSize, 1, 0), inside = Math.Clamp((mask - 118) * 13, 0, 255) / 255, edge = Math.Clamp(255 - Math.Abs(mask - Edge) * 11, 0, 255) / 255;
                    if (inside > 0 || edge > 0)
                    {
                        // a little more contrast and light than the game's own dark picture
                        double Bright(int channel) => Math.Clamp(((Sample(tile.Colors, tile.Size, 3, channel) - 70) * 1.25 + 70) * 1.25, 0, 255);
                        blue += (Bright(0) - blue) * inside;
                        green += (Bright(1) - green) * inside;
                        red += (Bright(2) - red) * inside;
                        blue += (rim.B - blue) * edge;
                        green += (rim.G - green) * edge;
                        red += (rim.R - red) * edge;
                    }
                }

                (data[at], data[at + 1], data[at + 2], data[at + 3]) = ((byte)blue, (byte)green, (byte)red, 255);
            }
        });
        BitmapSource result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, data, width * 4);
        result.Freeze();
        return result;
    }
}
