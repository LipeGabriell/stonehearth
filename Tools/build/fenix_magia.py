"""Empacota a fênix aprovada (EXTRA-13, Voo da Fênix) em Resources/Magias/fenix.bytes, para o Client/PhoenixBird.cs.
Uso: python Tools/build/fenix_magia.py <preview_fenix_voo.py>
Lê só a função bird() do gerador aprovado (B com a crista da A). Formato: int32 com o número de voxels, 7 cores RGB, e por
voxel cinco bytes: x, y, z (com sinal), a cor (0 a 6) e as faces à mostra (bits +x −x +y −y +z −z)."""
import ast, math, pathlib, struct, sys
import numpy as np
fonte = pathlib.Path(sys.argv[1]).read_text(encoding='utf-8')
func = next(n for n in ast.parse(fonte).body if isinstance(n, ast.FunctionDef) and n.name == 'bird')
func.decorator_list = []
env = dict(A=lambda *x: np.array(x, float), sin=math.sin, cos=math.cos, pi=math.pi)
exec(compile(ast.Module([func], []), 'bird', 'exec'), env)
pal, vox = env['bird']()
out = [struct.pack('<i', len(vox))] + [bytes.fromhex(c) for c in pal]
for (x, y, z), h in vox.items():
    faces = sum(1 << i for i, d in enumerate([(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)]) if (x + d[0], y + d[1], z + d[2]) not in vox)
    if faces: out.append(struct.pack('<bbbBB', x, y, z, h, faces))
out[0] = struct.pack('<i', len(out) - 1 - len(pal))
dst = pathlib.Path(__file__).resolve().parents[2] / 'Assets/Game/Client/Resources/Magias/fenix.bytes'
dst.write_bytes(b''.join(out)); print(dst, len(vox), 'voxels,', len(out) - 1 - len(pal), 'à mostra,', dst.stat().st_size, 'bytes')
