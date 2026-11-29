from PIL import Image, ImageDraw, ImageFont
F=lambda s,b=False: ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans%s.ttf'%('-Bold' if b else ''),s)
BG=(24,24,30); PANEL=(36,36,46); LINE=(70,70,86); GOLD=(240,190,70); TXT=(225,225,232); DIM=(150,150,165)
GREEN=(60,190,110)
W,H=1500,900
im=Image.new('RGB',(W,H),BG); d=ImageDraw.Draw(im)
d.text((30,18),'Ludra - Bingo: sicheres Feld (Entwurf des Overlays)',font=F(26,True),fill=GOLD)
d.text((30,56),'Echte Daten aus dem Kampf vom 29.11.2026, 23:08:55 Uhr. Norden oben. Das Feld ist 0,2 s nach der Ansage bekannt.',font=F(15),fill=DIM)
def grid(x0,y0,c,safe,boss=True,label=True,show_text=True):
    d.rectangle([x0-4,y0-4,x0+6*c+4,y0+6*c+4],fill=PANEL,outline=LINE)
    for r in range(6):
        for k in range(6):
            x=x0+k*c; y=y0+r*c
            s=(k,r)==safe
            d.rectangle([x+2,y+2,x+c-2,y+c-2],fill=(36,120,80) if s else (46,46,60),outline=GREEN if s else LINE,width=4 if s else 1)
            if s and show_text:
                d.text((x+c/2,y+c/2),'SICHER',font=F(int(c*0.22),True),fill=(255,255,255),anchor='mm')
            elif s:
                d.text((x+c/2,y+c/2),'S',font=F(int(c*0.5),True),fill=(255,255,255),anchor='mm')
            if label and not s and c>60:
                d.text((x+8,y+6),f'{"ABCDEF"[k]}{r+1}',font=F(14),fill=(95,95,115))
    if boss:
        cx,cy=x0+3*c,y0+3*c; rr=max(6,int(c*0.14))
        d.ellipse([cx-rr,cy-rr,cx+rr,cy+rr],fill=GOLD)
        if c>60: d.text((cx+rr+6,cy-rr-4),'Ludra',font=F(15,True),fill=GOLD)
# main
c=100; x0,y0=100,130
grid(x0,y0,c,(5,4))
d.text((x0+3*c,y0-26),'N',font=F(18,True),fill=DIM,anchor='mm')
d.text((x0+3*c,y0+6*c+24),'S',font=F(18,True),fill=DIM,anchor='mm')
d.text((x0-24,y0+3*c),'W',font=F(18,True),fill=DIM,anchor='mm')
d.text((x0+6*c+24,y0+3*c),'O',font=F(18,True),fill=DIM,anchor='mm')
d.text((x0,y0+6*c+50),'Letzter Durchgang: sicher ist F5 = Ostrand, 5. Reihe von Norden',font=F(18,True),fill=TXT)
d.text((x0,y0+6*c+78),'Feld 6 m x 6 m, Boss-Mitte (gelb) liegt auf dem Gitterkreuz in der Arenamitte.',font=F(14),fill=DIM)
# right: 5 other runs
d.text((830,110),'Alle Durchgänge dieser Sitzung (immer woanders)',font=F(18,True),fill=TXT)
runs=[((1,3),'22:39'),((3,1),'22:46'),((4,3),'22:54'),((5,0),'23:00'),((5,4),'23:08 (oben)')]
runs=[((1,3),'Durchgang 2, 22:39'),((3,1),'Durchgang 3, 22:46'),((4,3),'Durchgang 4, 22:54'),((5,0),'Durchgang 5, 23:00'),((5,4),'Durchgang 6, 23:08')]
cc=62
for i,(s,lab) in enumerate(runs):
    col=i%3; row=i//3
    gx=830+col*215; gy=160+row*300
    grid(gx,gy,cc//1 if False else 32,s,label=False,show_text=False)
    d.text((gx,gy+6*32+14),lab,font=F(13),fill=TXT)
    d.text((gx,gy+6*32+34),f'{"ABCDEF"[s[0]]}{s[1]+1}',font=F(14,True),fill=GREEN)
d.text((830,780),'Die Felder A1 (links oben) bis F6 (rechts unten) sind im Overlay beschriftet.',font=F(14),fill=DIM)
d.text((830,806),'Gelber Punkt = Ludra, grünes Feld = sicher.',font=F(14),fill=DIM)
im.save('bingo_vorschau.png')
