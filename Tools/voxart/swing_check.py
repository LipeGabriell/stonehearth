"""Where a held tool goes in the work swing (VillagerModel's 'working' branch), as ClipProbe sees
it: the lowest voxel centre above the feet over the stroke, and how close it comes to x 10."""
import math, sys
sys.path.insert(0, __import__("os").path.dirname(__import__("os").path.abspath(__file__)))
import villager

TORSO_Y, HAND_Y = 5.5, 8.5


def rotx(deg, v):
    a = math.radians(deg); c, s = math.cos(a), math.sin(a)
    x, y, z = v
    return (x, y * c - z * s, y * s + z * c)


def lerp(a, b, t):
    return a + (b - a) * t


def check(model, steps=60, verbose=False):
    handY = HAND_Y - TORSO_Y
    worst = (1e9, None, None)
    inner = (1e9, None)
    for i in range(steps + 1):
        s = i / steps
        hand = (lerp(11, 8.5, s ** 3), lerp(handY + 4, handY, s), lerp(-1, 8.5, s))
        theta = lerp(-130, 5, s)
        lean = lerp(-5, 12, s)
        for p in model.v:
            q = rotx(theta, p)
            q = (q[0] + hand[0], q[1] + hand[1], q[2] + hand[2])
            q = rotx(lean, q)
            y = TORSO_Y + q[1]
            if y < worst[0]:
                worst = (y, p, round(s, 2))
            if s < 0.6 and q[0] < inner[0]:
                inner = (q[0], p)
    return worst, inner


if __name__ == "__main__":
    for kind in villager.TOOLS:
        if kind == "spear":   # a lança não desce de cima: golpeia em estocada (VillagerModel)
            continue
        (y, p, s), (x, px) = check(villager.tool(kind))
        flag = "  <-- in the ground" if y < 0.3 else ""
        print(f"{kind:8s} lowest {y:6.2f} at {p} s={s}   innermost x {x:5.2f} at {px}{flag}")
