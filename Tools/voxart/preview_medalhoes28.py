from PIL import Image, ImageDraw, ImageFont, ImageOps, ImageFilter
from pathlib import Path
from math import sin
R=Path('Assets/Game/Client/Resources')
O=Path('Captures/Arte/inicio-main/medalhoes28')
O.mkdir(exist_ok=True)
ink='#452620'; gold='#ffcf73'; paper='#fae7ba'; teal='#165655'; dark='#29191a'
def art(n):return Image.open(R/(n+'.png')).convert('RGBA')
def paste(a,x,y,w,h):
 a=ImageOps.fit(a,(w,h),method=Image.Resampling.LANCZOS)
 im.paste(a,(x-w//2,y-h//2),a)
def icon(n,x,y,s):paste(art('Sprites/uiicons/'+n),x,y,s,s)
def txt(x,y,t,s,c=ink,ser=False):
 f=ImageFont.truetype('C:/Windows/Fonts/georgiab.ttf' if ser else str(R/'Fonts/Baloo2-ExtraBold.ttf'),s)
 d.text((x,y),t,c,font=f,anchor='mm')
def box(x,y,w,h,c,b=None,k=2):
 d.rectangle((x,y,x+w-1,y+h-1),c,b,k)
def gem(x,y,r,c):
 d.polygon([(x-r,y),(x,y-r),(x+r,y),(x,y+r)],c)
def frame(x,y,w,h):
 m=Image.new('L',im.size);ImageDraw.Draw(m).rectangle((x,y+12,x+w,y+h+12),170)
 im.paste((26,14,12),mask=m.filter(ImageFilter.GaussianBlur(12)))
 for i,c in [(0,dark),(5,'#c38647'),(8,'#743b27'),(14,'#53281e'),(17,'#dda354'),(19,ink)]:
  box(x+i,y+i,w-2*i,h-2*i,c)
 for a in [x+11,x+w-12]:
  for b in [y+11,y+h-12]:
   gem(a,b,10,ink);gem(a,b,7,gold);gem(a,b,3,'#b06326')
def page(x,y,w,h):
 for i,c in [(8,'#a06c41'),(5,'#f4ce87'),(3,'#c08a51'),(0,paper)]:box(x,y+i,w,h,c,'#ba864d')
 box(x+9,y+9,w-18,h-18,None,'#d5ac6c')
def button(x,y,w,t,n,main=False):
 box(x-w//2-2,y-28,w+4,62,dark)
 box(x-w//2,y-26,w,58,'#a96128' if main else '#103436')
 box(x-w//2,y-26,w,51,gold if main else teal,'#fff0ba' if main else '#559586')
 icon(n,x-w//2+32,y,34);txt(x+18,y,t,25,ink if main else paper)
def base(t=0):
 global im,d
 im=art('Inicio').resize((1600,900))
 for x,y,w in [(-.08,.02,.34),(.72,-.09,.41),(.61,.68,.47),(-.12,.60,.39)]:
  a=art('NuvemInicio').resize((round(1600*w),round(810*w)))
  im.paste(a,(round(x*1600+75*sin(t*.06+y*8)),round(y*900)),a.getchannel('A').point(lambda z:z*.89))
 im=Image.blend(im.convert('RGB'),Image.new('RGB',im.size,(10,26,33)),.14)
 d=ImageDraw.Draw(im)
def logo(x,y,w):
 a=art('MarcaInicio');paste(a,x,y,w,round(w*a.height/a.width))
def draw(k,s):
 base()
 t,n=('Continuar','house') if s else ('Jogar','mapa')
 opts=([('Mundos','mapa')] if s else [])+[('Configurações','engrenagem'),('Sair','porta_saida')]
 import numpy as np
 logo(800,210,622)
 frame(391,333,818,410)
 for x in [414,804]:
  page(x,354,382,357)
  X=np.arange(378)[None,:];Y=np.arange(353)[:,None]
  u=X if x==804 else 377-X
  v=1-.26*np.exp(-u/15)-.07*np.exp(-(377-u)/10)+.035*np.sin(u/96)+np.random.default_rng(4).normal(0,.009,(353,378))-.04*(Y/353)**3
  im.paste(Image.fromarray(np.clip(v[:,:,None]*[248,226,181],0,255).astype('uint8')),(x+2,356))
  box(x+13,367,356,331,None,'#bd8950',1)
  for a in [x+13,x+368]:
   for b in [367,697]:gem(a,b,6,'#ac6d37');gem(a,b,3,gold)
 for y in [400,516,632]:
  box(778,y,44,16,ink);box(781,y+2,38,11,'#ac642c');box(781,y+4,38,4,gold)
 def flourish(x,y):
  for h in [-1,1]:
   d.line((x+14*h,y,x+h*105,y),'#b68343',2)
   for r in [25,38,51]:
    for j in [-1,1]:d.polygon([(x+h*r,y),(x+h*(r+4),y+j*7),(x+h*(r+13),y+j*9),(x+h*(r+8),y+j*3)],'#9e7037')
  gem(x,y,9,'#9e572f');gem(x,y,5,gold)
 def ribbon(x,y,col,n):
  paste(art('Faixa'+col),x,y,56,76);icon(n,x,y+2,32)
 a=art('CantoInicio'+('0' if s else '1'))
 title='Pedra Mansa' if s else 'Um novo começo'
 sub='Dia 48   •   23 aldeões' if s else 'Escolha seu mundo'
 from math import cos,pi
 col=[teal,'#254768','#833824'][k-1]
 def disc(x,y,r,c):d.ellipse((x-r,y-r,x+r,y+r),c)
 def pt(r,u):return (605+round(r*cos(u)),491+round(r*sin(u)))
 def leaf(x,y,u,l,c):
  def p(i,j):return (x+i*cos(u)-j*sin(u),y+i*sin(u)+j*cos(u))
  d.polygon([p(0,0),p(l*.36,-6),p(l*.75,-5),p(l,0),p(l*.65,6),p(l*.35,5)],c)
  d.polygon([p(0,0),p(l*.36,-6),p(l*.75,-5),p(l,0)],'#699365' if k==1 else '#e4ae4e')
 if k==2:
  for j in range(16):
   u=j*pi/8
   d.polygon([pt(103,u-.17),pt(147 if j%8==0 else 114,u),pt(103,u+.17)],ink)
   d.polygon([pt(104,u-.12),pt(139 if j%8==0 else 110,u),pt(104,u)],gold)
 if k==3:
  for j in range(32):
   x,y=pt(101,j*pi/16);disc(x,y,11,ink);disc(x,y,9,'#bc7637');disc(x,y,6,gold)
 for r,c in [(106,ink),(103,'#e2a555'),(101,'#ffe4a2'),(99,col),(93,ink),(91,gold),(88,ink)]:disc(605,491,r,c)
 for j in range(48):
  x,y=pt(96,j*pi/24);gem(x,y,3 if j%3==0 else 1,gold)
 mask=Image.new('L',(344,344));ImageDraw.Draw(mask).ellipse((0,0,343,343),255)
 im.paste(ImageOps.fit(a,(172,172)),(519,405),mask.resize((172,172)))
 if k!=2:
  for h in [-1,1]:
   def stem(u):return (605+h*round(127*cos(u)),491+round(119*sin(u)))
   d.line([stem(i/100) for i in range(-48,140)],'#674625',3)
   for j in range(10):
    u=1.25-j*.18;x,y=stem(u)
    for l in [-1,1]:
     t0=u-pi/2+l*.59
     leaf(x,y,t0 if h==1 else pi-t0,22 if l==1 else 16,col)
    if j%3==0:disc(x,y,4,ink);disc(x,y,3,'#ef983e')
 else:
  for h in [-1,1]:
   for j in range(5):gem(605+h*(113-j*6),535+j*14,5,'#aa7438')
 def plaque(x,y,w,h,c):
  for q,z in [(0,dark),(3,'#c2833b'),(5,gold),(7,c)]:
   b=w-q;e=h-q
   d.polygon([(x+i,y+j) for i,j in [(-b+13,-e),(b-13,-e),(b,-e+13),(b,e-13),(b-13,e),(-b+13,e),(-b,e-13),(-b,-e+13)]],z)
 if k==3:
  plaque(605,623,150,28,col);txt(605,622,title,24,paper,True)
 else:
  for r,c in [(22,ink),(19,gold),(16,col)]:disc(605,586,r,c)
  icon('house' if s else ('bussola' if k==2 else 'sapling'),605,586,26)
  txt(605,633,title,26,col,True)
 if s:
  icon('sol',514,671,24);txt(559,671,'Dia 48',19);icon('people',622,671,26);txt(687,671,'23 aldeões',19)
 else:txt(605,671,sub,20)
 if k==2:
  ribbon(1104,375,'Azul','estrela')
  txt(964,401,'Índice',25,col,True)
 else:flourish(995,395)
 for j,(label,ic) in enumerate([(t,n)]+opts):
  y=458+j*64 if s else 467+j*79
  if j==0:
   plaque(995,y,150,35,col)
   icon('house' if s else 'mapa',890,y,36);txt(1006,y,label,28,'#ffedbd',True)
   gem(1116,y,7,gold)
  else:
   if k==3:
    box(854,y-25,282,51,'#efd29d','#bf8950',1)
   elif j>1:
    box(863,y-(32 if s else 39),264,1,'#c69b60')
   icon(ic,891,y,35);txt(1016,y,label,23,ink,True)
 if k!=2:ribbon(738,744,'Mar' if k==1 else 'Vinho','folha' if k==1 else 'crown')
 im.save(O/f"A2{'abc'[k-1]}-{'com' if s else 'sem'}.png")
sheet=Image.new('RGB',(1440,855))
for j in range(3):
 for s in range(2):
  draw(j+1,s);sheet.paste(im.crop((380,320,1220,795)).resize((480,272)),(480*j,272*s))
  if s:sheet.paste(im.resize((480,270)),(480*j,565))
sheet.save(O/'grade.jpg',quality=96)

