"""Prévia das carroças aprovadas com o aldeão a pé. Rodar a partir da raiz."""
from pathlib import Path
import icons
import villager as v
from things import cart_study
from PIL import Image, ImageDraw, ImageFont


def pulling(style, loaded, stride):
    cells = {}

    def add(part, dx=0, dy=0, dz=0):
        for (x, y, z), color in part.v.items():
            pos = (x+dx, y+dy, z+dz)
            assert pos not in cells, (part.name, pos)
            cells[pos] = color

    for part in cart_study(style, loaded, False):
        add(part)
    for side in (-1, 1):
        # A palma envolve a ponta de couro de 3 x 3, aberta atrás.
        grip = v.cart_hand()
        boot = v.boot()
        if side < 0:
            grip = grip.mirrored('mao_esquerda')
            boot = boot.mirrored('pe_esquerdo')
        add(grip, 7*side, 9, 29)
        add(boot, 3*side, 1 + int(stride*side == -2), 34+side*stride)
    add(v.torso('worker'), 0, 5, 35)
    add(v.head(), 0, 15, 36)
    add(v.hair(0), 0, 15, 36)
    return [(cells, icons.IDENTITY, (0,0,0))]


def sheet():
    out = Image.new("RGB", (1560, 1210), "#f6efdf")
    draw = ImageDraw.Draw(out)

    def title(x, y, text, size):
        font = ImageFont.truetype("segoeuib.ttf", size)
        draw.text((x, y), text, font=font, anchor="mm", fill="#543924")

    def shot(parts, x, y, yaw, pitch, scale):
        view = icons.mul(icons.rot_x(pitch), icons.rot_y(yaw))
        pic = icons.render(parts, view, size=820, scale=scale, supersample=2)
        bounds = pic.getbbox()
        assert min(bounds[:2]) > 0 and max(bounds[2:]) < pic.width
        pic = pic.crop(bounds)
        out.paste(pic, (x-pic.width//2, y-pic.height//2), pic)

    title(780, 42, "Aldeão puxando a carroça", 38)
    for x, style, name in [(395,'campo','A   ·   Vila'), (1165,'viagem','C   ·   Mercadores')]:
        title(x,103,name,28)
        shot(pulling(style,True,3),x,343,52,21,10)
        shot(pulling(style,False,-2),x,803,90,0,10)
    draw.line((40,580,1520,580),fill="#d1bda1",width=2)
    title(780,610,"De perfil   ·   sem carga",23)
    title(780,1000,"Encaixe das mãos nos cabos",23)
    grip = pulling("campo",False,0)[0][0]
    detail = {p:c for p,c in grip.items() if 6 <= p[1] <= 12 and p[2] >= 22}
    shot([(detail,icons.IDENTITY,(0,0,0))],780,1110,0,90,10)
    target = Path("Captures/Arte/condutor.png")
    target.parent.mkdir(parents=True, exist_ok=True)
    out.save(target)


if __name__ == "__main__":
    for step in range(-3,4):
        pulling("campo",True,step)
        pulling("viagem",True,step)
    sheet()
