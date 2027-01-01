"""Diorama ortográfico para o menu. Render estático e nuvens independentes."""
from PIL import Image,ImageDraw,ImageFilter,ImageFont
from math import *
import random,uuid,re
from pathlib import Path
r=random.Random(114); R=Path('Assets/Game/Client/Resources')
def save(im,name):
 p=R/(name+'.png');im.save(p)
 m=Path(str(p)+'.meta')
 if not m.exists():m.write_text(re.sub('guid: [0-9a-f]+','guid: '+uuid.uuid4().hex,(R/'Inicio.png.meta').read_text(),count=1).replace('filterMode: 0','filterMode: 1'))
def shade(c,k):return tuple(min(255,int(i*k)) for i in bytes.fromhex(c))
S=22
def proj(x,y,z):return (int(W/2+(x*.84-y*.54)*S),int(H/2+(x*.54+y*.84)*S*.74-z*.67*S))
def cube(x,y,z,a,b,h,c):
 p=[proj(x,y,z+h),proj(x+a,y,z+h),proj(x+a,y+b,z+h),proj(x,y+b,z+h)]
 q=[proj(x,y,z),proj(x+a,y,z),proj(x+a,y+b,z),proj(x,y+b,z)]
 for i,k in [(1,.58),(2,.78)]:
  j=(i+1)%4;d.polygon([q[i],q[j],p[j],p[i]],shade(c,k))
 d.polygon(p,shade(c,1))
W,H=3840,2160
im=Image.new('RGB',(W,H),'#406f73');d=ImageDraw.Draw(im)
def river(x):return 12*sin(x/17)-.28*x+2*sin(x/6)
def level(x,y):
 a=abs(y-river(x))
 return 0 if a<5 else 1 if a<7 else min(2+int((a-7)/4),2+int(max(0,(sin(x/10)+cos(y/11)+.7*sin((x-y)/9)+.4)*3)*min(1,abs(y+19)/21)))
def village(x,y):return (x-35)**2+(y+20)**2<22**2
trees=[]
for x in range(-130,131):
 for y in range(-130,131):
  h=level(x,y);u,v=proj(x,y,h)
  if not(-120<u<W+120 and -100<v<H+380):continue
  if village(x,y) and h>1:h=2
  a=abs(y-river(x))
  c='258da3' if a<3 else '42b4ba' if h==0 else 'f0d79e' if h==1 else 'a1bb53' if h<4 else '86a74d' if h<7 else '68874a' if h<9 else '969990'
  if h==0 and r.random()<.026:c='8edddd'
  road=h>0 and (abs(x-37)<1.4 or village(x,y) and abs(y+20)<1.4)
  if road:c='d0a668'
  k=.97+.06*r.random()+.035*sin(x/3+y/4)
  if h>1 and level(x-1,y)>h:k*=.78
  cube(x,y,h-3,1,1,3,bytes(shade(c,k)).hex())
  if h>1 and not road and not village(x,y) and r.random()<.034+.06*(sin(x/8)*cos(y/7)+1):trees.append((x,y,h))
def tree(x,y,h):
 s=r.uniform(.6,1.25)
 d.polygon([proj(x+i*s,y+j*s,h+.02) for i,j in [(-1,-1),(3,-1),(5,1),(1,2)]],(75,111,62))
 cube(x-.3,y-.3,h,.6,.6,2,'835334')
 c=r.choice(['3c8450','638f34','88ac38','408550','558b3a','a2b934','327965','53873c','d69437'])
 for i,w in enumerate(r.choice([[3.2,2.8,1.7],[3.3,2.5,1.6,.8],[3.5,3.6,2.3]])):
  w*=s;cube(x-w/2,y-w/2,h+1+i*1.24*s,w,w,1.3*s,bytes(shade(c,.88+i*.09)).hex())
def house(x,y,h):
 cube(x-3,y-2,h,6,4,3.6,'ffe2a7')
 for dx in [-3,0,2.7]:cube(x+dx,y+2,h,.34,.25,3.6,'764629')
 cube(x-2,y+2,h,1.4,.3,2.5,'723a26')
 for j in [-1.5,.6]:cube(x+3,y+j,h+1,.1,1.1,1.4,'673e2b');cube(x+3.1,y+j+.1,h+1.2,.1,.8,1,'ffbc51')
 for i in range(6):
  cube(x-3.55,y-2.9+i*.46,h+3.3+i*.48,7.1,5.8-i*.92,.54,['803d2d','b64825','c6562c','c85629','d86732','f69849'][i])
 cube(x-2,y-.3,h+5,1,1,2,'8e6b57');cube(x-2.1,y-.4,h+7,1.2,1.2,.35,'d6a272')
for i in range(-6,7):
 y=int(river(37))+i;cube(35,y,1.6,4,.97,.4,'bd8151')
 for x in [35,38.7]:cube(x,y,2,.3,1,.42,'68402a')
for x,y,h,f in sorted([(x,y,h,tree) for x,y,h in trees]+[(x,y,2,house) for x,y in [(23,-27),(32,-27),(44,-26),(30,-14),(45,-14)]]+[(x,y,2,tree) for x,y in [(21,-23),(22,-14),(41,-32),(28,-34),(48,-18),(19,-16)]],key=lambda t:t[0]*.54+t[1]*.84):f(x,y,h)
save(im.resize((1920,1080),Image.Resampling.LANCZOS),'Inicio')
W,H=1200,720
im=Image.new('RGBA',(W,H));d=ImageDraw.Draw(im)
for x in range(-12,14):
 for y in range(-9,10):
  a=sin(x/3)+cos(y/3)+2-(x/8)**2-(y/6)**2
  if a>0:cube(x,y,0,1,1,1+int(a)*1.3,'fffdf6')
save(im.resize((600,360),Image.Resampling.LANCZOS),'NuvemInicio')
# Marca com relevo, faixas de tecido e rebites.
im=Image.new("RGBA",(1600,420));d=ImageDraw.Draw(im)
font=ImageFont.truetype('C:/Windows/Fonts/georgiab.ttf',229)
for y,w,col in [(49,22,'#301b1b'),(40,17,'#904322'),(28,15,'#46251d'),(27,5,'#f9b344'),(21,1,'#fff1bc')]:
 d.text((798,y+37),'Aconchego',anchor='mt',font=font,stroke_width=w,stroke_fill=col,fill=col)
save(im.crop(im.getbbox()),'MarcaInicio')
for name,c in [('Mar','227877'),('Sol','c48029'),('Vinho','a84632'),('Azul','355681')]:
 im=Image.new("RGBA",(240,320));d=ImageDraw.Draw(im)
 for m,k in [(0,.24),(5,1.25),(10,1),(18,.83),(21,1)]:
  d.polygon([(m,m),(239-m,m),(239-m,285-m),(120,319-m),(m,285-m)],shade(c,k))
 for x in (22,202):
  d.rectangle((x,16,x+16,33),'#462b21');d.rectangle((x+2,17,x+13,29),'#e6ac53');d.rectangle((x+3,18,x+10,22),'#ffebae')
 save(im,'Faixa'+name)
# Cenas dos espaços vazios. Nunca substituem a foto de uma partida salva.
valley=Image.open(R/'Inicio.png')
for j,(x,y) in enumerate([(1100,340),(240,185),(905,540),(1420,454)]):
 save(valley.crop((x,y,x+476,y+244)).resize((428,220),Image.Resampling.LANCZOS),'CantoInicio'+str(j))
