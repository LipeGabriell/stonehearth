from pathlib import Path
from uuid import uuid4
import re
from PIL import Image,ImageDraw
R=Path('Assets/Game/Client/Resources')
def export(pic,name):
 p=R/(name+'.png')
 pic.save(p)
 meta=Path(str(p)+'.meta')
 if not meta.exists():
  src=(R/'MarcaInicio.png.meta').read_text()
  meta.write_text(re.sub(r'guid: [a-f0-9]{32}', 'guid: '+uuid4().hex,src, count=1).replace('enableMipMap: 1','enableMipMap: 0').replace('textureCompression: 1','textureCompression: 0'))
source=Path('Tools/voxart/preview_medalhoes28.py').read_text(encoding='utf-8-sig').split('sheet=Image.new')[0]
source=source.replace(' base()',' global im,d\n im=Image.new("RGBA",(1600,900));d=ImageDraw.Draw(im)').replace(' logo(800,210,622)','').replace(' im.save(O/f"A2',' return\n im.save(O/f"A2')
source=source.replace(' def flourish',' export(im.crop((391,333,1209,743)),"AtlasLivro")\n def flourish')
source=source.replace('  txt(605,633,title,26,col,True)','  pass').replace("  icon('sol',514,671,24);txt(559,671,'Dia 48',19);icon('people',622,671,26);txt(687,671,'23 aldeões',19)","  pass")
exec(source)
for state in [False,True]:
 draw(2,state)
 if state:
  d.ellipse((519,405,690,576),fill=(0,0,0,0))
  discmask=Image.new('L',im.size);ImageDraw.Draw(discmask).ellipse((583,564,627,608),255)
  # Preservar selo sobre a janela transparente.
  prev=im.copy();draw(2,True);prev.paste(im,(0,0),discmask);im=prev
 export(im.crop((391,333,1209,743)),'AtlasSalvo' if state else 'AtlasNovo')

worlds=Path('Tools/voxart/preview_mundos_c2.py').read_text(encoding='utf-8-sig')
exec(worlds.split('\nstart()')[0])
im=Image.new('RGBA',(1600,900));d=ImageDraw.Draw(im)
exec(worlds[worlds.index('rect(180,221'):worlds.index('for i,x in enumerate([504')])
export(im.crop((180,206,1420,746)),'AtlasMundos')
im=Image.new('RGBA',(1600,900));d=ImageDraw.Draw(im)
exec(worlds[worlds.index('def tab('):worlds.index("finish('C2')")])
export(im.crop((1413,286,1515,411)),'AtlasAba')
exec('if True:\n'+worlds[worlds.index(" f=ImageFont.truetype('C:/"):worlds.index(' button(123')])
export(im.crop((570,35,1030,155)),'AtlasTitulo')
