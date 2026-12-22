"""
Os estudos de bichos de onde sai a fauna aprovada do adendo H4 (`h4.py`): o cervo da floresta, o
lobo e o urso dos estudos de fauna, copiados sem mudança de `animals.py` do pacote de arte
(Captures/Arte/Modelos-Astra/fontes/Tools/voxart). O jogo ainda desenha os bichos de antes
(`animals.py`); daqui só saem o cervo-branco e os espíritos da floresta.
"""
from voxlib import Model
from things import _chip


def _antlers(m, style, brow, length, beam, tip):
    b = m.box
    for s in (-1, 1):
        def rack(x, y, depth, x1, y1, depth1, color=beam):
            b(x*s, brow+y, length+depth, x1*s, brow+y1, length+depth1, color)
        rack(2, 1, 3, 4, 4, 5)
        rack(3, 4, 2, 7, 6, 4)
        rack(3, 4, 5, 4, 7, 6, tip)
        if style == "a":
            rack(6, 5, 1, 8, 9, 3)
            rack(7, 7, 0, 11, 9, 2)
            rack(10, 9, 0, 11, 12, 2, tip)
            rack(6, 9, 2, 7, 12, 3, tip)
        elif style == "b":
            rack(6, 5, 1, 8, 11, 3)
            rack(7, 8, -1, 10, 10, 1)
            rack(9, 10, -2, 11, 14, 0, tip)
            rack(6, 10, 2, 7, 14, 3, tip)
            rack(10, 10, 0, 14, 11, 1)
            rack(13, 11, 0, 14, 13, 1, tip)
        else:
            rack(6, 4, 1, 11, 7, 4)
            rack(9, 6, -1, 14, 9, 3)
            rack(13, 8, -2, 15, 11, 0, tip)
            rack(10, 9, 2, 11, 11, 3, tip)
            rack(7, 7, 3, 8, 10, 4, tip)


def forest_deer(style, kind):
    """Garupa alta, peito profundo, pescoço em degraus e olhos sob a testa."""
    stag, fawn = kind == "cervo", kind == "filhote"
    coat, dark, light, beam, tip = {
        "a": ("CRUST","LEATHER","FUR_CREAM","WOOD_DARK","WOOD_LIGHT"),
        "b": ("SACK","SACK_SHADE","WHITE","WOOD_DEEP","WOOD"),
        "c": ("FUR_DARK","WOOD_DEEP","FUR_LIGHT","SACK_SHADE","STRAW_LIGHT"),
    }[style]
    if fawn:
        coat = {"a":"BREAD","b":"CREAM_SHADE","c":"FUR"}[style]
    m = Model("v3_" + kind + "_" + style)
    b = m.box
    w, l, floor, back = (3,6,7,12) if fawn else (5,11,10,19) if stag else (4,9,10,17)
    # Contorno longitudinal da barriga, garupa e ombro.
    for z in range(-l,l+1):
        flank = z <= -l+4 or z >= l-5
        width = w - int(not flank) - int(z in (-l,l))
        low = floor - int(z>0) - int(z>=l-4) + int(z==-l)
        high = back + int(-l+1<=z<=-l+4 or l-4<=z<l)
        b(-width+1,low,z,width-1,high,z,coat)
        b(-width,low+1,z,width,high-1,z,coat)
        b(2-width,low,z,width-2,low,z,light)
    b(-1,back-2,-l-2,1,back,-l-1,light)
    b(-1,back,-l-2,1,back+1,-l+1,coat)
    for s in (-1,1):
        for rear in (True,False):
            z = -l+2 if rear else l-3
            x = w-1 if not fawn else 3
            knee = z-1 if rear else z
            foot = knee+int(rear)
            b((x-2)*s,floor-2,z-1,x*s,floor+2,z+2,coat)
            b((x-1)*s,floor-3,z,x*s,floor,z+2,coat)
            b((x-1)*s,floor//2,knee,x*s,floor-3,knee+2,coat)
            b((x-1)*s,1,foot,x*s,floor//2,foot+1,dark)
            b((x-1)*s,0,foot,x*s,1,foot+2,"CHARCOAL")
        if fawn or (style=="a" and not stag):
            for z in (-l+2,0,l-4):
                m.paint((w-1)*s,back-2,z,w*s,back-1,z+1,light)
    chin = back + (1 if fawn else 3 if stag else 2)
    # Garganta que se afina até a mandíbula.
    for y in range(floor,chin+4):
        t = (y-floor)/(chin+3-floor)
        z = l+round(5*t)
        r = (4 if stag else 3) - int(t>.55) - int(fawn and t<.56)
        b(-r,y,z-5,r,y,z, dark if stag and t<.66 else coat)
        b(1-r,y,z+1,r-1,y,z+1,light if t>.34 else dark if stag else coat)
    h = 5 if stag or fawn else 4
    brow = chin+7
    face = l+11
    b(-h,chin+1,face-8,h,brow-1,face-1,coat)
    _chip(m,-h,h,face-8,face-1,chin+1,brow-1)
    b(1-h,chin,face-7,h-1,brow,face,coat)
    b(2-h,brow+1,face-6,h-2,brow+1,face-2,coat)
    for s in (-1,1):
        # Orelhas largas abertas para fora com miolo claro.
        b((h-1)*s,brow-2,face-7,(h+3)*s,brow,face-4,coat)
        b((h+1)*s,brow,face-7,(h+5)*s,brow+2,face-5,coat)
        b((h+4)*s,brow+2,face-7,(h+5)*s,brow+3,face-5,dark)
        b((h+1)*s,brow-1,face-4,(h+3)*s,brow,face-4,light)
        b((h+2)*s,brow+1,face-5,(h+4)*s,brow+1,face-5,"MOUTH" if fawn else light)
        # Olho vertical, com uma faixa clara abaixo.
        b((h-1)*s,chin+2,face,(h-2)*s,chin+4,face,"COAL")
        m.set((h-2)*s,chin+4,face,"WHITE")
        b((h-1)*s,chin+1,face,(h-2)*s,chin+1,face,light)
        b(h*s,chin+1,face-3,h*s,chin+2,face-2,light)
    length = 2 if fawn else 3
    b(-2,chin,face,2,chin+2,face+length,coat)
    b(-1,chin+3,face,1,chin+3,face+1,coat)
    b(-2,chin-1,face-2,2,chin,face+length,light)
    b(-1,chin+1,face+length,1,chin+2,face+length+1,"CHARCOAL")
    if style=="b":
        b(-1,chin+4,face,1,brow,face,light)
        b(-1,chin+3,face+1,1,chin+3,face+1,light)
    if stag:
        _antlers(m,style,brow,face-9,beam,tip)
    return m


def wolf_study(style, pup=False):
    """Lobos e lobinhos de frente para +z, em voxels do mundo."""
    m = Model(("lobinho_" if pup else "lobo_") + style)
    b = m.box
    coat, mantle, light, muzzle, eyes = {
        "a": ("IRON", "IRON_DARK", "SILVER_ORE_DARK", "FUR_CREAM", "HONEY"),
        "b": ("WHITE_SHADE", "STONE_LIGHT", "WHITE", "WHITE", "SKY"),
        "c": ("FUR_DARK", "WOOD_DEEP", "FUR", "SACK", "HONEY_DARK"),
    }[style]
    if pup:
        coat, mantle = light, coat
    w, rear, fore, low, high = (3,-6,5,4,10) if pup else (4,-10,9,8,16)
    if style == "b" and not pup:
        w += 1
    # Lombo com sela larga e cintura recolhida à frente das ancas.
    b(1-w, low, rear, w-1, high, fore, coat)
    b(-w, low+1, rear+1, w, high-1, fore-1, coat)
    b(1-w, high, rear+1, w-1, high, fore-2, mantle)
    b(-w, high-2, rear+2, w, high-1, 2, mantle)
    b(1-w, low, rear+2, w-1, low, fore, light)
    b(1-w, low-1, 2, w-1, low, fore, muzzle)
    # Patas traseiras dobradas e pés mais largos que a canela.
    for s in (-1,1):
        for back in (True,False):
            z = rear+2 if back else fore-3
            x = (w-1)*s
            bend = int(back and not pup)
            b(x-s,low-2,z-1,x+s,high-3,z+2,coat)
            b(x-s,1,z-bend,x,low-2,z+1,light)
            b(x-s,0,z-bend,x+s,1,z+2,muzzle)
            if back:
                b(x-s,low,z,x+2*s,high-3,z+2,coat)
        # Colar de pelos em dois degraus e peito afilado.
        b((w-1)*s,low+1,fore-4,(w+1)*s,high,fore,coat)
        b(w*s,high-2,fore-3,(w+1)*s,high,fore+1,mantle)
        b((w-1)*s,low+1,fore-1,w*s,low+3,fore,light)
        if not pup:
            b(w*s,low+4,fore-3,(w+2)*s,high-1,fore-1,coat)
            b(w*s,low+5,fore-4,(w+1)*s,high+1,fore,mantle)
            b(w*s,low+2,fore-2,(w+1)*s,low+4,fore,light)
            if style == "b":
                b((w+1)*s,low+4,fore-3,(w+2)*s,high,fore,light)
    b(1-w,low,fore,w-1,high+1,fore+2,coat)
    b(2-w,low,fore+2,w-2,high-2,fore+2,muzzle)
    b(-1,low-1,fore+2,1,low+1,fore+2,muzzle)
    b(1-w,high+1,fore-3,w-1,high+1,fore+1,mantle)
    # Cauda espessa de ponta clara.
    for j in range(7 if pup else 12):
        y = high-2-j//2
        if style=="b":
            y += max(0,j-6)//2
        radius = 1 if pup or j<2 or j>9 else 2
        b(-radius,y-radius,rear-j,radius,y+radius,rear-j,
          muzzle if j>=(4 if pup else 9) else mantle if j<3 else coat)
    h, chin = (4,6) if pup else (5,11)
    top = chin+(6 if pup else 8)
    z = fore+(7 if pup else 9)
    b(-h,chin+1,fore,h,top-1,z-1,coat)
    _chip(m,-h,h,fore,z-1,chin+1,top-1)
    b(1-h,chin,fore+1,h-1,top,z,coat)
    b(2-h,top,fore+2,h-2,top,z-1,mantle)
    for s in (-1,1):
        b(h*s,chin+1,fore+2,(h+1)*s,chin+3,z-2,light)
        b((h-1)*s,chin,z-2,(h-2)*s,chin+2,z,muzzle)
        b((h-1)*s,chin+3,z,(h-2)*s,chin+4,z,"COAL")
        m.set((h-2)*s,chin+4,z,"WHITE" if pup else eyes)
        if not pup:
            b((h-1)*s,chin+5,z,(h-2)*s,chin+5,z,mantle)
        # Orelhas com base larga e parte interna contrastante.
        b((h-3)*s,top,fore+1,h*s,top+2,fore+4,mantle)
        b((h-2)*s,top+2,fore+1,h*s,top+3,fore+3,mantle)
        if pup:
            b((h-1)*s,top+4,fore+1,h*s,top+4,fore+3,mantle)
        else:
            b((h-1)*s,top+4,fore+1,h*s,top+5,fore+3,mantle)
        b((h-2)*s,top+1,fore+4,(h-1)*s,top+2,fore+4,"MOUTH" if pup else light)
    length = 2 if pup else 5
    b(-2,chin,z,2,chin+2,z+length,muzzle)
    b(-1,chin+2,z,1,chin+3,z+length-1,coat)
    b(-1,chin+2,z+length,1,chin+3,z+length+1,"COAL")
    m.set(0,chin+1,z+length,"INK")
    return m


def bear_study(style, cub=False):
    """Ursos com cernelha alta, mãos pesadas e focinho saliente."""
    m = Model(("ursinho_" if cub else "urso_") + style)
    b = m.box
    fur, shadow, ridge, patch = {
        "a": ("FUR_DARK","WOOD_DEEP","FUR","FUR_LIGHT"),
        "b": ("CHARCOAL","COAL","COAL_LIGHT","SACK"),
        "c": ("FUR_CREAM","SACK_SHADE","CREAM_SHADE","WHITE"),
    }[style]
    if cub and style=="a":
        fur, shadow, ridge = "FUR","FUR_DARK","FUR_LIGHT"
    w, rear, front, low, top = (5,-7,6,4,12) if cub else (9,-15,13,7,23)
    if style=="c" and not cub:
        front += 3
        w -= 1
    # Garupa, barriga e ombros avançados, com mais volume na frente.
    b(-w,low,rear,w,top-2,front,fur)
    _chip(m,-w,w,rear,front,low,top-2)
    b(1-w,top-1,rear+1,w-1,top,front-1,fur)
    b(2-w,low-1,rear+3,w-2,low,front-2,shadow if style!="c" else ridge)
    rise = 1 if cub or style=="c" else 4 if style=="a" else 2
    b(1-w,top,0,w-1,top+rise-1,front, ridge)
    b(3-w,top+rise,2,w-3,top+rise,front-2,ridge)
    b(-1,low+3,rear-2,1,low+5,rear-1,fur)
    b(1-w,low,front,w-1,top-1,front+2,fur)
    for s in (-1,1):
        for hind in (True,False):
            z = rear+1 if hind else front-(3 if cub else 6)
            width = 3 if cub else 6
            outer = w if hind else w+1
            inner = outer-width+1
            b(inner*s,1,z,outer*s,low+4,z+width-1,fur)
            b((inner+1)*s,low,z,(outer+1)*s,top-(3 if hind else 1),z+width,fur)
            b(inner*s,0,z,outer*s,2 if cub else 3,z+width,shadow if style!="c" else ridge)
            if not cub:
                for claw in (inner,inner+2,inner+4):
                    m.set(claw*s,0,z+width+1,"SACK_SHADE" if style!="c" else "INK")
            if not hind:
                b((outer-1)*s,top-4,z,(outer+1)*s,top-1,z+width-1,ridge)
    if not cub:
        # A garupa desce atrás das ancas. A barriga sobe entre as patas.
        m.clear(-w, top-4, rear, w, top, rear+1)
        m.clear(-w, low-1, rear+6, w, low, front-7)
        for s in (-1,1):
            m.clear(w*s,low,rear+6,w*s,top-2,front-7)
            b(w*s,low-2,rear+2,(w+1)*s,top-5,rear+6,fur)
            b((w+1)*s,low+1,rear+3,(w+2)*s,top-7,rear+6,fur)
            b(w*s,low-2,front-5,(w+2)*s,top-3,front,fur)
            b((w+2)*s,low+2,front-4,(w+3)*s,top-5,front-1,fur)
            b(w*s,top-3,front-6,(w+1)*s,top,front-1,ridge)
            b((w-2)*s,top-1,front-7,w*s,top+1,front-2,ridge)
            b((w-4)*s,0,front+1,(w+1)*s,2,front+2,shadow if style!="c" else ridge)
            for x in (w-4,w-2,w):
                m.set(x*s,0,front+3,"SACK_SHADE" if style!="c" else "INK")
    # Plastrão claro do urso-negro.
    if style=="b":
        for s in (-1,1):
            b(s,low+2,front+2,(w-2)*s,low+3,front+2,patch)
            b((w-3)*s,low+3,front+2,(w-1)*s,low+5,front+2,patch)
        b(-1,low+1,front+2,1,low+2,front+2,patch)
    h, chin = (5,7) if cub else (8,13)
    brow = chin+(7 if cub else 12)
    nose = front+(8 if cub else 12)
    b(-h,chin+1,front,h,brow-1,nose-1,fur)
    _chip(m,-h,h,front,nose-1,chin+1,brow-1)
    b(1-h,chin,front+1,h-1,brow,nose,fur)
    b(2-h,brow+1,front+2,h-2,brow+1,nose-2,fur)
    cheek = 2 if cub else 4
    for s in (-1,1):
        b(h*s,chin+1,front+3,(h+1)*s,chin+cheek,nose-2,fur)
        x = (h-2)*s
        b(x,chin+cheek+1,nose,x-s,chin+cheek+3,nose,"COAL")
        m.set(x-s,chin+cheek+3,nose,"WHITE" if cub else "HONEY" if style=="b" else "FUR_LIGHT")
        if not cub:
            b(x+s,chin+cheek+4,nose,x-s,chin+cheek+4,nose,ridge)
        y = brow-1
        b((h-2)*s,y,front+2,(h+1)*s,y+4,front+5,fur)
        b((h-1)*s,y+5,front+2,h*s,y+5,front+5,fur)
        b((h-1)*s,y+2,front+5,h*s,y+3,front+5,shadow)
    width = 2 if cub else 4
    tip = nose+(3 if cub else 5)
    b(-width,chin,nose,width,chin+cheek+1,tip,patch)
    _chip(m,-width,width,nose,tip,chin,chin+cheek+1)
    b(1-width,chin+cheek+1,nose,width-1,chin+cheek+2,tip-1,patch)
    b(1-width,chin+cheek,tip,width-1,chin+cheek+1,tip+1,"COAL")
    if not cub:
        b(-2,chin+cheek-1,tip,2,chin+cheek,tip+1,"COAL")
    b(0,chin+1,tip,0,chin+cheek-1,tip,"INK")
    return m
