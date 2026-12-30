import os
import struct
import math
from PIL import Image

def csm1(i):
    return (i & ~0x18) | ((i & 0x08) << 1) | ((i & 0x10) >> 1)

def process_texture(png_path, target_size=(256, 256)):
    img = Image.open(png_path).convert('RGB')
    if img.size != target_size:
        img = img.resize(target_size, Image.Resampling.BILINEAR)
    q = img.quantize(colors=256, method=Image.Quantize.MEDIANCUT)
    pal = q.getpalette()
    clut = [0] * 256
    for i in range(256):
        r, g, b = pal[i*3], pal[i*3+1], pal[i*3+2]
        clut[csm1(i)] = r | (g << 8) | (b << 16) | (0x80 << 24)
    pixels = list(q.getdata())
    return pixels, clut

print('Processando texturas...')
police_tex_path = 'D:/HALF_LIFE_2_PS2_PORT/ENGINE_TEST_120MIN/04_INTERMEDIATE/metrocop_sheet.png'
police_tex, police_clut = process_texture(police_tex_path)

# Salvar textura.png do policial caso necessário
police_img = Image.open(police_tex_path).convert('RGB').resize((256, 256), Image.Resampling.BILINEAR)

# Carregar VVD e VTX do Policial
with open('D:/HALF_LIFE_2_PS2_PORT/REAL_HL2_ASSET_IMPORT/03_EXTRACTION/police.vvd', 'rb') as f:
    vvd_p = f.read()
vdataStart = struct.unpack('<I', vvd_p[56:60])[0]

raw_police = []
for i in range(3740):
    off = vdataStart + i * 48
    w = struct.unpack('<3f', vvd_p[off:off+12])
    b = struct.unpack('<4B', vvd_p[off+12:off+16])
    px, py, pz = struct.unpack('<3f', vvd_p[off+16:off+28])
    u, v = struct.unpack('<2f', vvd_p[off+40:off+48])
    raw_police.append({
        'pos': (px, py, pz),
        'bones': b,
        'weights': w,
        'uv': (u, 1.0 - v)
    })

with open('D:/HALF_LIFE_2_PS2_PORT/REAL_HL2_ASSET_IMPORT/03_EXTRACTION/police.xbox.vtx', 'rb') as f:
    vtx_p = f.read()

p_indices = []
for i in range(21948, 21948 + 3200 * 2, 2):
    p_indices.append(struct.unpack_from('<H', vtx_p, i)[0])

p_tris = []
for i in range(len(p_indices) - 2):
    i0, i1, i2 = p_indices[i], p_indices[i+1], p_indices[i+2]
    if i0 == i1 or i1 == i2 or i0 == i2:
        continue
    if i % 2 == 1:
        p_tris.append((i1, i0, i2))
    else:
        p_tris.append((i0, i1, i2))

print(f'Policial base: {len(p_tris)} triangulos')

def rot_xz(x, z, deg, px, pz):
    rad = math.radians(deg)
    c, s = math.cos(rad), math.sin(rad)
    dx, dz = x - px, z - pz
    return px + dx * c - dz * s, pz + dx * s + dz * c

def rot_yz(y, z, deg, py, pz):
    rad = math.radians(deg)
    c, s = math.cos(rad), math.sin(rad)
    dy, dz = y - py, z - pz
    return py + dy * c - dz * s, pz + dy * s + dz * c

r_arm_all = {14, 15, 16, 32, 33, 34, 35, 36, 37, 38, 39, 40}
r_forearm = {15, 16, 32, 33, 34, 35, 36, 37, 38, 39, 40}
r_hand = {16, 32, 33, 34, 35, 36, 37, 38, 39, 40}

l_arm_all = {9, 10, 11, 47, 48, 49, 50, 51, 52, 53, 54, 55}
l_forearm = {10, 11, 47, 48, 49, 50, 51, 52, 53, 54, 55}

sh_r = (6.0, 1.5, 58.5)
sh_l = (-6.0, 1.5, 58.5)
elb_r = (16.0, 1.8, 47.0)
elb_l = (-16.0, 1.8, 47.0)

def generate_pose_vertices(pose_type):
    posed = []
    hand_r_pos = [0.0, 0.0, 0.0]
    hand_count = 0

    for v in raw_police:
        px, py, pz = v['pos']
        b = v['bones']
        w = v['weights']
        
        rw = sum(wi for bi, wi in zip(b[:3], w) if bi in r_arm_all)
        rfw = sum(wi for bi, wi in zip(b[:3], w) if bi in r_forearm)
        rhw = sum(wi for bi, wi in zip(b[:3], w) if bi in r_hand)
        
        lw = sum(wi for bi, wi in zip(b[:3], w) if bi in l_arm_all)
        lfw = sum(wi for bi, wi in zip(b[:3], w) if bi in l_forearm)

        if pose_type == 'idle':
            if lw > 0.05:
                px, pz = rot_xz(px, pz, 68.0 * lw, sh_l[0], sh_l[2])
                if lfw > 0.05:
                    py, pz = rot_yz(py, pz, -15.0 * lfw, elb_l[1], elb_l[2])
            if rw > 0.05:
                px, pz = rot_xz(px, pz, -62.0 * rw, sh_r[0], sh_r[2])
                if rfw > 0.05:
                    py, pz = rot_yz(py, pz, -22.0 * rfw, elb_r[1], elb_r[2])

        elif pose_type == 'warn':
            if lw > 0.05:
                px, pz = rot_xz(px, pz, 30.0 * lw, sh_l[0], sh_l[2])
                py, pz = rot_yz(py, pz, -45.0 * lw, sh_l[1], sh_l[2])
            if rw > 0.05:
                px, pz = rot_xz(px, pz, -25.0 * rw, sh_r[0], sh_r[2])
                py, pz = rot_yz(py, pz, -55.0 * rw, sh_r[1], sh_r[2])
                if rfw > 0.05:
                    py, pz = rot_yz(py, pz, 65.0 * rfw, elb_r[1], elb_r[2])

        elif pose_type == 'strike':
            if lw > 0.05:
                py, pz = rot_yz(py, pz, 35.0 * lw, sh_l[1], sh_l[2])
                px, pz = rot_xz(px, pz, 50.0 * lw, sh_l[0], sh_l[2])
            if rw > 0.05:
                py, pz = rot_yz(py, pz, -70.0 * rw, sh_r[1], sh_r[2])
                px, pz = rot_xz(px, pz, -45.0 * rw, sh_r[0], sh_r[2])
                if rfw > 0.05:
                    py, pz = rot_yz(py, pz, -30.0 * rfw, elb_r[1], elb_r[2])

        # Coordenadas PS2 (metros): Z do Source vira Y (altura), Y do Source vira Z (profundidade)
        ps2_x = px * 0.0254
        ps2_y = pz * 0.0254
        ps2_z = py * 0.0254
        
        if rhw > 0.5:
            hand_r_pos[0] += ps2_x
            hand_r_pos[1] += ps2_y
            hand_r_pos[2] += ps2_z
            hand_count += 1
            
        posed.append(((ps2_x, ps2_y, ps2_z), v['uv']))

    if hand_count > 0:
        hand_r_pos = [c / hand_count for c in hand_r_pos]
    else:
        hand_r_pos = [0.25, 0.95, -0.10]
        
    return posed, hand_r_pos

def build_stunstick(hand_pos, pose_type):
    hx, hy, hz = hand_pos
    if pose_type == 'idle':
        dx, dy, dz = 0.05, -0.60, -0.15
    elif pose_type == 'warn':
        dx, dy, dz = 0.02, 0.65, -0.20
    else:
        dx, dy, dz = -0.10, -0.45, -0.50
        
    length = math.sqrt(dx*dx + dy*dy + dz*dz)
    ux, uy, uz = dx/length, dy/length, dz/length
    
    px, py, pz = -uz, 0.0, ux
    plen = math.sqrt(px*px + pz*pz)
    if plen < 1e-4:
        px, py, pz = 1.0, 0.0, 0.0
    else:
        px, py, pz = px/plen, 0.0, pz/plen
    qx = uy * pz - uz * py
    qy = uz * px - ux * pz
    qz = ux * py - uy * px
    
    stick_verts = []
    radius = 0.024
    tip_radius = 0.030
    steps = 4
    for i in range(steps):
        a0 = i * 2.0 * math.pi / steps
        a1 = (i + 1) * 2.0 * math.pi / steps
        c0, s0 = math.cos(a0), math.sin(a0)
        c1, s1 = math.cos(a1), math.sin(a1)
        
        b0 = (hx + (px*c0 + qx*s0)*radius, hy + (py*c0 + qy*s0)*radius, hz + (pz*c0 + qz*s0)*radius)
        b1 = (hx + (px*c1 + qx*s1)*radius, hy + (py*c1 + qy*s1)*radius, hz + (pz*c1 + qz*s1)*radius)
        
        m0 = (hx + dx*0.75 + (px*c0 + qx*s0)*radius, hy + dy*0.75 + (py*c0 + qy*s0)*radius, hz + dz*0.75 + (pz*c0 + qz*s0)*radius)
        m1 = (hx + dx*0.75 + (px*c1 + qx*s1)*radius, hy + dy*0.75 + (py*c1 + qy*s1)*radius, hz + dz*0.75 + (pz*c1 + qz*s1)*radius)
        
        t0 = (hx + dx + (px*c0 + qx*s0)*tip_radius, hy + dy + (py*c0 + qy*s0)*tip_radius, hz + dz + (pz*c0 + qz*s0)*tip_radius)
        t1 = (hx + dx + (px*c1 + qx*s1)*tip_radius, hy + dy + (py*c1 + qy*s1)*tip_radius, hz + dz + (pz*c1 + qz*s1)*tip_radius)
        
        stick_verts.append((b0, (0.5, 0.5), (0.2, 0.2, 0.25)))
        stick_verts.append((b1, (0.5, 0.5), (0.2, 0.2, 0.25)))
        stick_verts.append((m1, (0.5, 0.5), (0.3, 0.3, 0.35)))
        stick_verts.append((b0, (0.5, 0.5), (0.2, 0.2, 0.25)))
        stick_verts.append((m1, (0.5, 0.5), (0.3, 0.3, 0.35)))
        stick_verts.append((m0, (0.5, 0.5), (0.3, 0.3, 0.35)))
        
        stick_verts.append((m0, (0.5, 0.5), (0.3, 0.9, 1.0)))
        stick_verts.append((m1, (0.5, 0.5), (0.3, 0.9, 1.0)))
        stick_verts.append((t1, (0.5, 0.5), (0.4, 1.0, 1.0)))
        stick_verts.append((m0, (0.5, 0.5), (0.3, 0.9, 1.0)))
        stick_verts.append((t1, (0.5, 0.5), (0.4, 1.0, 1.0)))
        stick_verts.append((t0, (0.5, 0.5), (0.4, 1.0, 1.0)))
        
    return stick_verts

base_ia = 'projects_ps2/MeuJogoPS2/assets/ia'
poses_map = {
    'police': 'idle',
    'police_warn': 'warn',
    'police_strike': 'strike'
}

for folder_name, p_name in poses_map.items():
    p_verts, hand_pos = generate_pose_vertices(p_name)
    tri_verts = []
    
    # Adicionar triângulos do policial
    for i0, i1, i2 in p_tris:
        v0, uv0 = p_verts[i0]
        v1, uv1 = p_verts[i1]
        v2, uv2 = p_verts[i2]
        tri_verts.append((v0, uv0))
        tri_verts.append((v1, uv1))
        tri_verts.append((v2, uv2))
        
    # Adicionar stunstick
    stick = build_stunstick(hand_pos, p_name)
    for spos, sst, scor in stick:
        tri_verts.append((spos, sst))
        
    total_verts = len(tri_verts)
    num_tris = total_verts // 3
    print(f'Exportando {folder_name}: {num_tris} triangulos ({total_verts} vertices)...')
    
    p_dir = os.path.join(base_ia, folder_name)
    os.makedirs(p_dir, exist_ok=True)
    
    # Salvar textura
    police_img.save(os.path.join(p_dir, 'textura.png'))
    police_img.save(os.path.join(p_dir, 'imagem.png'))
    police_img.resize((64, 64)).save(os.path.join(p_dir, 'icone.png'))
    
    # Gravar objeto.json
    with open(os.path.join(p_dir, 'objeto.json'), 'w', encoding='utf-8') as f:
        f.write('{\n')
        f.write('  "versao": 1,\n')
        f.write(f'  "pedido": "{folder_name}",\n')
        f.write(f'  "pasta": "{folder_name}",\n')
        f.write(f'  "nome": "{folder_name}",\n')
        f.write(f'  "descricao": "Guarda Metrocop Pose {folder_name} (Half-Life 2)",\n')
        f.write('  "promptImagem": "Combine Metrocop Original",\n')
        f.write('  "material": "metrocop",\n')
        f.write('  "falas": [],\n')
        f.write('  "semente": 0,\n')
        f.write('  "voz": "",\n')
        f.write('  "tipo": "Objeto",\n')
        f.write('  "alturaMetros": 1.85,\n')
        f.write('  "esqueleto": "",\n')
        f.write('  "pontilhado": false,\n')
        f.write('  "imagem": "imagem.png",\n')
        f.write('  "icone": "icone.png",\n')
        f.write('  "textura": "textura.png",\n')
        f.write('  "malha": "malha.obj",\n')
        f.write('  "malhaOriginal": "",\n')
        f.write(f'  "faces": {num_tris},\n')
        f.write('  "texturaNoProjeto": "",\n')
        f.write('  "etapas": ["Ideacao", "Imagens", "Modelagem"]\n')
        f.write('}\n')
        
    # Gravar malha.obj
    # REGRA FUNDAMENTAL: Ps2Projeto.cs faz: pos.Add(new Vector3(v[k].X, -v[k].Y, v[k].Z));
    # Portanto, no OBJ o Y deve ser NEGATIVO (-ps2_y) para sair POSITIVO no PS2!
    # E para manter a orientação das faces e normais apontando para fora, invertemos os índices (1, 3, 2).
    with open(os.path.join(p_dir, 'malha.obj'), 'w', encoding='utf-8') as f:
        f.write(f'# Half-Life 2 Authentic Combine Pose: {folder_name}\n')
        f.write(f'# Triangles: {num_tris}\n')
        
        # Escrever vertices (com Y negativo)
        for (vx, vy, vz), (u, v) in tri_verts:
            f.write(f'v {vx:.4f} {-vy:.4f} {vz:.4f}\n')
            
        # Escrever coordenadas de textura
        # IaOrquestrador.cs faz: vts.Add(new Vector2(F(1), 1 - F(2)));
        # Logo, se passamos (1.0 - v), ele faz 1 - (1 - v) = v!
        for (vx, vy, vz), (u, v) in tri_verts:
            f.write(f'vt {u:.4f} {1.0 - v:.4f}\n')
            
        # Escrever faces (1-based, swapping 2 e 3 para preservar winding order)
        for t in range(num_tris):
            base_idx = t * 3 + 1
            f.write(f'f {base_idx}/{base_idx} {base_idx+2}/{base_idx+2} {base_idx+1}/{base_idx+1}\n')

print('Exportacao concluida com sucesso!')
