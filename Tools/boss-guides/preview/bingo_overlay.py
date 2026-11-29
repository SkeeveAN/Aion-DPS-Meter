from PIL import Image, ImageDraw, ImageFont
S='/tmp/claude-1000/-home-ralf-development-apps-dmg-meter/8c5fbc6e-f3ad-44d3-b996-e7aae91958e7/'
F=lambda s,b=False: ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans%s.ttf'%('-Bold' if b else ''),s)
GOLD=(252,196,60); BGP=(31,41,54); ROW=(36,48,62); RB=(46,62,80); TXT=(232,236,242); DIM=(150,165,185); RED=(240,90,90); GREEN=(60,200,120)
W,H=1260,1130
im=Image.new('RGB',(W,H),(20,24,30)); d=ImageDraw.Draw(im)
d.rounded_rectangle([34,44,W-36,H-60],8,fill=BGP,outline=GOLD,width=3)
def row(y,h,title,sub,right,rc=GOLD,hi=False,dim=False,border=None):
    d.rounded_rectangle([80,y,1180,y+h],12,fill=(30,40,52) if hi else ROW,outline=border or (GOLD if hi else RB),width=4 if hi else 2)
    d.text((110,y+16),title,font=F(34 if hi else 28,True),fill=DIM if dim else TXT)
    d.text((110,y+(64 if hi else 58)),sub,font=F(25),fill=(110,125,145) if dim else (190,205,225))
    if right: d.text((1150,y+(48 if hi else 40)),right,font=F(32 if hi else 28,True),fill=rc,anchor='ra')
row(76,122,'Schwanz','Tank: den Schwanz blocken','✓',DIM,dim=True)
# bingo expanded
y=212; h=470
d.rounded_rectangle([80,y,1180,y+h],12,fill=(30,40,52),outline=GOLD,width=4)
d.text((110,y+16),'Bingo',font=F(36,True),fill=TXT)
d.text((1150,y+22),'JETZT',font=F(34,True),fill=GOLD,anchor='ra')
d.text((110,y+70),'Zu deinen Zahlen gehen,',font=F(24),fill=(190,205,225))
d.text((110,y+100),'Kugeln aufnehmen,',font=F(24),fill=(190,205,225))
d.text((110,y+130),'dann ins grüne Feld.',font=F(24,True),fill=GREEN)
d.text((110,y+215),'Sicheres Feld:',font=F(22),fill=DIM)
d.text((110,y+245),'F5',font=F(64,True),fill=GREEN)
d.text((110,y+330),'Ostrand, 5. Reihe',font=F(22),fill=DIM)
d.text((110,y+358),'von Norden',font=F(22),fill=DIM)
c=56; gx=1150-6*c-10; gy=y+78
d.rectangle([gx-8,gy-8,gx+6*c+8,gy+6*c+8],fill=(22,30,40),outline=RB,width=2)
for r in range(6):
    for k in range(6):
        x=gx+k*c; yy=gy+r*c; s=(k,r)==(5,4)
        d.rectangle([x+2,yy+2,x+c-2,yy+c-2],fill=(36,130,86) if s else (44,58,75),outline=GREEN if s else (60,78,100),width=4 if s else 1)
cx,cy=gx+3*c,gy+3*c; d.ellipse([cx-9,cy-9,cx+9,cy+9],fill=GOLD)
d.text((gx+3*c,gy-24),'N',font=F(18,True),fill=DIM,anchor='mm')
d.text((gx+3*c,gy+6*c+26),'S',font=F(18,True),fill=DIM,anchor='mm')
d.text((gx-26,gy+3*c),'W',font=F(18,True),fill=DIM,anchor='mm')
d.text((gx+6*c+22,gy+3*c),'O',font=F(18,True),fill=DIM,anchor='mm')
row(696,122,'Atem','Raus aus dem Kegel vor dem Boss','11 s')
row(832,122,'Stampfen','Zwei lila Kreise breiten sich aus: ausweichen','17 s')
row(968,122,'Doppelschlag','Ausweichen oder blocken','22 s')
d.text((40,H-40),'Entwurf: Ludra-Führer-Overlay während Bingo (Feld F5 = Beispiel vom letzten Durchgang, 23:08)',font=F(20),fill=DIM)
im.save('bingo_overlay_vorschau.png')
# context
sc=Image.open(S+'images/1.png').convert('RGB')
p=im.crop((34,44,W-36,H-60)).resize((int((W-70)*0.5),int((H-104)*0.5)))
ctx=sc.crop((1300,700,2760,1439))
# panel origin in original: x 2110, y 925 -> in ctx
ctx.paste(p,(2110-1300,925-700-0))
ctx.save('bingo_overlay_im_bild.png')
