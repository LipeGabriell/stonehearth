"""Estudos de Mundos. Executar na raiz. Sem gravação em Assets."""
from PIL import Image,ImageDraw,ImageFont,ImageOps,ImageEnhance
from pathlib import Path
R=Path('Assets/Game/Client/Resources')
O=Path('Captures/Arte/inicio-main')
cream='#fff1ce'; gold='#ffd278'; dark='#302022'; ink='#513225'; paper='#f6e4ba'
names=['Pedra Mansa','Vale do Cedro','Mundo 3','Mundo 4']
icons=['house','arvore','mais','mais']
colors=['Mar','Azul','Sol','Vinho']
def art(n):return Image.open(R/(n+'.png')).convert('RGBA')
def paste(i,x,y,w,h,fit=False):
 a=ImageOps.fit(i,(w,h)) if fit else i.resize((w,h),Image.Resampling.LANCZOS)
 im.paste(a,(x,y),a)
def icon(n,x,y,w):paste(art('Sprites/uiicons/'+n),x-w//2,y-w//2,w,w)
def rect(x,y,w,h,c,line=None,b=2):d.rectangle((x,y,x+w-1,y+h-1),c,line,b)
def txt(x,y,t,s,c=cream,align='mm',face='Baloo2-ExtraBold',stroke=0):
 f=ImageFont.truetype(str(R/'Fonts'/(face+'.ttf')),s)
 d.text((x,y),t,font=f,fill=c,anchor=align,stroke_width=stroke,stroke_fill=dark)
def start():
 global im,d
 im=art('Inicio').resize((1600,900))
 for x,y,w in [(8,43,370),(1250,-85,480),(1140,620,540),(-140,585,480)]:paste(art('NuvemInicio'),x,y,w,int(w*.6))
 im=Image.blend(im,Image.new('RGBA',im.size,'#132224'),.49)
 d=ImageDraw.Draw(im)
 f=ImageFont.truetype('C:/Windows/Fonts/georgiab.ttf',74)
 for y,st,c in [(103,7,dark),(99,4,'#a55127'),(95,1,cream)]:d.text((800,y),'Mundos',font=f,fill=c,anchor='mm',stroke_width=st,stroke_fill=c)
 button(123,814,166,'Voltar','esq',False)
def button(x,y,w,t,n,primary=True):
 x-=w//2
 rect(x-3,y-26,w+6,61,dark)
 rect(x,y-23,w,54,'#af672d' if primary else '#50332a')
 rect(x,y-23,w,47,gold if primary else '#784831',cream if primary else '#bc8857')
 icon(n,x+29,y+1,28)
 txt(x+w//2+15,y+2,t,22,ink if primary else cream)
def picture(x,y,w,h,i):
 rect(x-5,y-5,w+10,h+10,dark,'#d99f58')
 paste(art('CantoInicio'+str(i)),x,y,w,h,True)
def stats(x,y,i,c=cream):
 icon('sol',x-103,y,26);txt(x-80,y,'Dia '+str([48,16][i]),19,c,'lm')
 icon('people',x+4,y,28);txt(x+25,y,['23 aldeões','9 aldeões'][i],19,c,'lm')
def date(x,y,i,c=cream):txt(x,y,['Hoje, 19:42','Ontem, 21:08'][i],17,c,face='Nunito-Bold')
def trash(x,y):
 rect(x-19,y-18,38,39,'#542826','#c98661');icon('lixeira',x,y,24)
def finish(k):im.convert('RGB').save(O/('mundos-'+k+'.png'))
start()
rect(180,221,1240,524,dark)
rect(183,206,1234,530,'#843f29',dark,5)
rect(193,216,1214,508,'#693827','#e0a45c',3)
for x in (211,805):
 rect(x,220,585,498,'#c59661',ink,2);rect(x,213,585,495,paper,'#ae763e',3)
 rect(x+11,224,563,473,None,'#d2ac71')
for y in [270,446,627]:
 rect(779,y,43,13,'#b57846',ink);rect(782,y+2,37,3,gold)
for i,x in enumerate([504,1096]):
 picture(x-252,253,504,201,i)
 paste(art('Faixa'+colors[i]),x-228,210,80,110);icon(icons[i],x-188,259,48)
 txt(x,496,names[i],36,ink)
 stats(x,539,i,ink);date(x,578,i,ink)
 button(x,636,208,'Jogar','play');trash(x+221,641)

for i,x in enumerate([744,856]):txt(x,670,str(i+1),19,'#95623b')
base=im.copy()
def tab(y,plus):
 x=1413
 for a,c in [(0,dark),(4,'#b97438'),(8,gold),(12,'#eab460')] if plus else [(0,dark),(4,'#91472b'),(8,'#d67b40'),(12,'#984c32')]:
  d.polygon([(x,y+a),(x+85-a,y+a),(x+101-a,y+16+a),(x+101-a,y+108-a),(x+85-a,y+124-a),(x,y+124-a)],c)
 rect(x,y+3,6,118,'#663321')
 if plus:
  u=x+25;v=y+30
  for a,c in [(0,ink),(3,'#fff5d4')]:
   d.polygon([(u+a,v+a),(u+33,v+a),(u+51-a,v+18),(u+51-a,v+64-a),(u+a,v+64-a)],c)
  d.polygon([(u+31,v+2),(u+31,v+20),(u+49,v+20)],ink)
  d.polygon([(u+34,v+6),(u+34,v+17),(u+45,v+17)],'#e5ba75')
  for a,c in [(0,ink),(2,'#398577')]:
   rect(u+19+a,v+23+a,13-2*a,35-2*a,c);rect(u+8+a,v+34+a,35-2*a,13-2*a,c)
 else:icon('dir',x+51,y+62,44)
tab(286,True)
finish('C2')
rect(1361,218,204,52,dark);rect(1365,222,196,44,'#552f23',gold)
txt(1463,245,'Novo mundo',23)
d.polygon([(1453,268),(1473,268),(1463,279)],dark)
finish('C2-foco')
im=base.copy();d=ImageDraw.Draw(im)
tab(410,False)
rect(671,782,258,57,dark);rect(675,786,250,49,'#623b2b','#c28c50')
txt(800,813,'Páginas 1–2 de 4',22)
finish('C2-cheio')
