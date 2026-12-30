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

print('Lendo texturas...')
bench_tex, bench_clut = process_texture('D:/HALF_LIFE_2_PS2_PORT/ENGINE_TEST_120MIN/04_INTERMEDIATE/bench01a.png')
police_tex, police_clut = process_texture('D:/HALF_LIFE_2_PS2_PORT/ENGINE_TEST_120MIN/04_INTERMEDIATE/metrocop_sheet.png')
floor_tex, floor_clut = process_texture('D:/HALF_LIFE_2_PS2_PORT/REAL_HL2_ASSET_IMPORT/04_CONVERSION/concretefloor001a.png')

# 1. Carregar Banco
with open('D:/HALF_LIFE_2_PS2_PORT/ENGINE_TEST_120MIN/03_EXTRACTED/bench01a.vvd', 'rb') as f:
    vvd_b = f.read()
b_raw_verts = []
for i in range(695):
    off = 80 + i * 48
    px, py, pz = struct.unpack('<3f', vvd_b[off+16:off+28])
    u, v = struct.unpack('<2f', vvd_b[off+40:off+48])
    ps2_x = px * 0.0254
    ps2_y = (pz + 19.5) * 0.0254
    ps2_z = py * 0.0254
    b_raw_verts.append(((ps2_x, ps2_y, ps2_z), (u, 1.0 - v)))

with open('D:/HALF_LIFE_2_PS2_PORT/ENGINE_TEST_120MIN/03_EXTRACTED/bench01a.xbox.vtx', 'rb') as f:
    vtx_b = f.read()
b_indices = []
for i in range(5468, 5468 + 990, 2):
    b_indices.append(struct.unpack_from('<H', vtx_b, i)[0])

b_tris = []
for i in range(len(b_indices) - 2):
    i0, i1, i2 = b_indices[i], b_indices[i+1], b_indices[i+2]
    if i0 == i1 or i1 == i2 or i0 == i2:
        continue
    if i % 2 == 1:
        b_tris.append((i1, i0, i2))
    else:
        b_tris.append((i0, i1, i2))

bench_pos, bench_cor, bench_st = [], [], []
for i0, i1, i2 in b_tris:
    for idx in (i0, i1, i2):
        pos, st = b_raw_verts[idx]
        bench_pos.extend(pos)
        bench_cor.extend((1.0, 1.0, 1.0))
        bench_st.extend(st)

print(f'Banco: {len(bench_pos)//3} vertices')

# 2. Carregar Chão de Concreto da Estação
floor_pos = [
    -5.0, 0.0, -4.0,   5.0, 0.0, -4.0,   5.0, 0.0,  8.0,
    -5.0, 0.0, -4.0,   5.0, 0.0,  8.0,  -5.0, 0.0,  8.0,
]
floor_cor = [0.9, 0.9, 0.95] * 6
floor_st = [
    0.0, 0.0,   4.0, 0.0,   4.0, 5.0,
    0.0, 0.0,   4.0, 5.0,   0.0, 5.0
]

# 3. Carregar Vértices Brutos do Policial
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

# Rotação auxiliar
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

def rot_xy(x, y, deg, px, py):
    rad = math.radians(deg)
    c, s = math.cos(rad), math.sin(rad)
    dx, dy = x - px, y - py
    return px + dx * c - dy * s, py + dx * s + dy * c

r_arm_all = {14, 15, 16, 32, 33, 34, 35, 36, 37, 38, 39, 40}
r_forearm = {15, 16, 32, 33, 34, 35, 36, 37, 38, 39, 40}
r_hand = {16, 32, 33, 34, 35, 36, 37, 38, 39, 40}

l_arm_all = {9, 10, 11, 47, 48, 49, 50, 51, 52, 53, 54, 55}
l_forearm = {10, 11, 47, 48, 49, 50, 51, 52, 53, 54, 55}
l_hand = {11, 47, 48, 49, 50, 51, 52, 53, 54, 55}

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
            # 1. Postura em Pé / Patrulha:
            # Braço esquerdo relaxado ao lado do corpo
            if lw > 0.05:
                px, pz = rot_xz(px, pz, 68.0 * lw, sh_l[0], sh_l[2])
                if lfw > 0.05:
                    py, pz = rot_yz(py, pz, -15.0 * lfw, elb_l[1], elb_l[2])
            # Braço direito relaxado ao lado com cassetete apontado para baixo
            if rw > 0.05:
                px, pz = rot_xz(px, pz, -62.0 * rw, sh_r[0], sh_r[2])
                if rfw > 0.05:
                    py, pz = rot_yz(py, pz, -22.0 * rfw, elb_r[1], elb_r[2])

        elif pose_type == 'warn':
            # 2. Postura de Ameaça:
            # Braço esquerdo levantado mandando afastar
            if lw > 0.05:
                px, pz = rot_xz(px, pz, 30.0 * lw, sh_l[0], sh_l[2])
                py, pz = rot_yz(py, pz, -45.0 * lw, sh_l[1], sh_l[2])
            # Braço direito com cassetete erguido apontando para Gordon
            if rw > 0.05:
                px, pz = rot_xz(px, pz, -25.0 * rw, sh_r[0], sh_r[2])
                py, pz = rot_yz(py, pz, -55.0 * rw, sh_r[1], sh_r[2])
                if rfw > 0.05:
                    py, pz = rot_yz(py, pz, 65.0 * rfw, elb_r[1], elb_r[2])

        elif pose_type == 'strike':
            # 3. Golpe com Stunstick:
            # Braço esquerdo para trás em equilíbrio
            if lw > 0.05:
                py, pz = rot_yz(py, pz, 35.0 * lw, sh_l[1], sh_l[2])
                px, pz = rot_xz(px, pz, 50.0 * lw, sh_l[0], sh_l[2])
            # Braço direito desferindo golpe para baixo e para frente
            if rw > 0.05:
                py, pz = rot_yz(py, pz, -70.0 * rw, sh_r[1], sh_r[2])
                px, pz = rot_xz(px, pz, -45.0 * rw, sh_r[0], sh_r[2])
                if rfw > 0.05:
                    py, pz = rot_yz(py, pz, -30.0 * rfw, elb_r[1], elb_r[2])

        # Converter para coordenadas PS2 (metros)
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
    # Gera a geometria 3D autêntica do Stunstick do Combine
    hx, hy, hz = hand_pos
    # Vetor de direção do bastão dependendo da pose
    if pose_type == 'idle':
        dx, dy, dz = 0.05, -0.60, -0.15
    elif pose_type == 'warn':
        dx, dy, dz = 0.02, 0.65, -0.20
    else: # strike
        dx, dy, dz = -0.10, -0.45, -0.50
        
    length = math.sqrt(dx*dx + dy*dy + dz*dz)
    ux, uy, uz = dx/length, dy/length, dz/length
    
    # Vetores perpendiculares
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
    # 4 faces longitudinais para o bastão (leve e eficiente para VU1 do PS2)
    radius = 0.024
    tip_radius = 0.030
    steps = 4
    for i in range(steps):
        a0 = i * 2.0 * math.pi / steps
        a1 = (i + 1) * 2.0 * math.pi / steps
        c0, s0 = math.cos(a0), math.sin(a0)
        c1, s1 = math.cos(a1), math.sin(a1)
        
        # Ponto na base (empunhadura)
        b0 = (hx + (px*c0 + qx*s0)*radius, hy + (py*c0 + qy*s0)*radius, hz + (pz*c0 + qz*s0)*radius)
        b1 = (hx + (px*c1 + qx*s1)*radius, hy + (py*c1 + qy*s1)*radius, hz + (pz*c1 + qz*s1)*radius)
        
        # Ponto no corpo médio
        m0 = (hx + dx*0.75 + (px*c0 + qx*s0)*radius, hy + dy*0.75 + (py*c0 + qy*s0)*radius, hz + dz*0.75 + (pz*c0 + qz*s0)*radius)
        m1 = (hx + dx*0.75 + (px*c1 + qx*s1)*radius, hy + dy*0.75 + (py*c1 + qy*s1)*radius, hz + dz*0.75 + (pz*c1 + qz*s1)*radius)
        
        # Ponto na ponta elétrica (cyan)
        t0 = (hx + dx + (px*c0 + qx*s0)*tip_radius, hy + dy + (py*c0 + qy*s0)*tip_radius, hz + dz + (pz*c0 + qz*s0)*tip_radius)
        t1 = (hx + dx + (px*c1 + qx*s1)*tip_radius, hy + dy + (py*c1 + qy*s1)*tip_radius, hz + dz + (pz*c1 + qz*s1)*tip_radius)
        
        # Triângulos da empunhadura e corpo
        stick_verts.append((b0, (0.5, 0.5), (0.2, 0.2, 0.25)))
        stick_verts.append((b1, (0.5, 0.5), (0.2, 0.2, 0.25)))
        stick_verts.append((m1, (0.5, 0.5), (0.3, 0.3, 0.35)))
        stick_verts.append((b0, (0.5, 0.5), (0.2, 0.2, 0.25)))
        stick_verts.append((m1, (0.5, 0.5), (0.3, 0.3, 0.35)))
        stick_verts.append((m0, (0.5, 0.5), (0.3, 0.3, 0.35)))
        
        # Triângulos da ponta elétrica (brilho ciano/elétrico)
        stick_verts.append((m0, (0.5, 0.5), (0.3, 0.9, 1.0)))
        stick_verts.append((m1, (0.5, 0.5), (0.3, 0.9, 1.0)))
        stick_verts.append((t1, (0.5, 0.5), (0.4, 1.0, 1.0)))
        stick_verts.append((m0, (0.5, 0.5), (0.3, 0.9, 1.0)))
        stick_verts.append((t1, (0.5, 0.5), (0.4, 1.0, 1.0)))
        stick_verts.append((t0, (0.5, 0.5), (0.4, 1.0, 1.0)))
        
    return stick_verts

poses_data = {}
for p_name in ['idle', 'warn', 'strike']:
    p_verts, hand_pos = generate_pose_vertices(p_name)
    pos_list, cor_list, st_list = [], [], []
    for i0, i1, i2 in p_tris:
        for idx in (i0, i1, i2):
            pos, st = p_verts[idx]
            pos_list.extend(pos)
            cor_list.extend((1.0, 1.0, 1.0))
            st_list.extend(st)
            
    # Adicionar Stunstick
    stick = build_stunstick(hand_pos, p_name)
    for spos, sst, scor in stick:
        pos_list.extend(spos)
        cor_list.extend(scor)
        st_list.extend(sst)
        
    poses_data[p_name] = (pos_list, cor_list, st_list)
    print(f'Pose {p_name}: {len(pos_list)//3} vertices com stunstick anexado')

# Gravar C modelos_ia.c
out_c = 'projects_ps2/MeuJogoPS2/src/modelos_ia.c'
with open(out_c, 'w', encoding='utf-8') as f:
    f.write('/* HALF-LIFE 2 NATIVE PS2 ENGINE: RECURSOS AUTENTICOS ADAPTADOS */\n')
    f.write('/* Modelos com poses autenticas de patrulha, ameaca e golpe (sem T-pose) */\n')
    f.write('#include "modelos_ia.h"\n\n')
    
    # 0. Banco
    f.write(f'static const float s_pos0[{len(bench_pos)}] = {{\n')
    for i in range(0, len(bench_pos), 9):
        f.write('    ' + ', '.join(f'{v:.4f}f' for v in bench_pos[i:i+9]) + ',\n')
    f.write('};\n')
    f.write(f'static const float s_cor0[{len(bench_cor)}] = {{\n')
    for i in range(0, len(bench_cor), 9):
        f.write('    ' + ', '.join(f'{v:.1f}f' for v in bench_cor[i:i+9]) + ',\n')
    f.write('};\n')
    f.write(f'static const float s_st0[{len(bench_st)}] = {{\n')
    for i in range(0, len(bench_st), 6):
        f.write('    ' + ', '.join(f'{v:.4f}f' for v in bench_st[i:i+6]) + ',\n')
    f.write('};\n')
    f.write(f'static const unsigned char s_tex0[{len(bench_tex)}] __attribute__((aligned(16))) = {{\n')
    for i in range(0, len(bench_tex), 32):
        f.write('    ' + ', '.join(f'0x{b:02x}' for b in bench_tex[i:i+32]) + ',\n')
    f.write('};\n')
    f.write(f'static const unsigned int s_clut0[256] __attribute__((aligned(16))) = {{\n')
    for i in range(0, 256, 8):
        f.write('    ' + ', '.join(f'0x{c:08X}u' for c in bench_clut[i:i+8]) + ',\n')
    f.write('};\n\n')
    
    # 1. Chão
    f.write(f'static const float s_pos1[{len(floor_pos)}] = {{\n')
    for i in range(0, len(floor_pos), 9):
        f.write('    ' + ', '.join(f'{v:.4f}f' for v in floor_pos[i:i+9]) + ',\n')
    f.write('};\n')
    f.write(f'static const float s_cor1[{len(floor_cor)}] = {{\n')
    for i in range(0, len(floor_cor), 9):
        f.write('    ' + ', '.join(f'{v:.2f}f' for v in floor_cor[i:i+9]) + ',\n')
    f.write('};\n')
    f.write(f'static const float s_st1[{len(floor_st)}] = {{\n')
    for i in range(0, len(floor_st), 6):
        f.write('    ' + ', '.join(f'{v:.4f}f' for v in floor_st[i:i+6]) + ',\n')
    f.write('};\n')
    f.write(f'static const unsigned char s_tex1[{len(floor_tex)}] __attribute__((aligned(16))) = {{\n')
    for i in range(0, len(floor_tex), 32):
        f.write('    ' + ', '.join(f'0x{b:02x}' for b in floor_tex[i:i+32]) + ',\n')
    f.write('};\n')
    f.write(f'static const unsigned int s_clut1[256] __attribute__((aligned(16))) = {{\n')
    for i in range(0, 256, 8):
        f.write('    ' + ', '.join(f'0x{c:08X}u' for c in floor_clut[i:i+8]) + ',\n')
    f.write('};\n\n')

    # Texturas do policial compartilhadas
    f.write(f'static const unsigned char s_police_tex[{len(police_tex)}] __attribute__((aligned(16))) = {{\n')
    for i in range(0, len(police_tex), 32):
        f.write('    ' + ', '.join(f'0x{b:02x}' for b in police_tex[i:i+32]) + ',\n')
    f.write('};\n')
    f.write(f'static const unsigned int s_police_clut[256] __attribute__((aligned(16))) = {{\n')
    for i in range(0, 256, 8):
        f.write('    ' + ', '.join(f'0x{c:08X}u' for c in police_clut[i:i+8]) + ',\n')
    f.write('};\n\n')

    # 2. police (idle)
    pos_i, cor_i, st_i = poses_data['idle']
    f.write(f'static const float s_pos2[{len(pos_i)}] = {{\n')
    for i in range(0, len(pos_i), 9):
        f.write('    ' + ', '.join(f'{v:.4f}f' for v in pos_i[i:i+9]) + ',\n')
    f.write('};\n')
    f.write(f'static const float s_cor2[{len(cor_i)}] = {{\n')
    for i in range(0, len(cor_i), 9):
        f.write('    ' + ', '.join(f'{v:.2f}f' for v in cor_i[i:i+9]) + ',\n')
    f.write('};\n')
    f.write(f'static const float s_st2[{len(st_i)}] = {{\n')
    for i in range(0, len(st_i), 6):
        f.write('    ' + ', '.join(f'{v:.4f}f' for v in st_i[i:i+6]) + ',\n')
    f.write('};\n\n')

    # 3. police_strike
    pos_s, cor_s, st_s = poses_data['strike']
    f.write(f'static const float s_pos3[{len(pos_s)}] = {{\n')
    for i in range(0, len(pos_s), 9):
        f.write('    ' + ', '.join(f'{v:.4f}f' for v in pos_s[i:i+9]) + ',\n')
    f.write('};\n')
    f.write(f'static const float s_cor3[{len(cor_s)}] = {{\n')
    for i in range(0, len(cor_s), 9):
        f.write('    ' + ', '.join(f'{v:.2f}f' for v in cor_s[i:i+9]) + ',\n')
    f.write('};\n')
    f.write(f'static const float s_st3[{len(st_s)}] = {{\n')
    for i in range(0, len(st_s), 6):
        f.write('    ' + ', '.join(f'{v:.4f}f' for v in st_s[i:i+6]) + ',\n')
    f.write('};\n\n')

    # 4. police_warn
    pos_w, cor_w, st_w = poses_data['warn']
    f.write(f'static const float s_pos4[{len(pos_w)}] = {{\n')
    for i in range(0, len(pos_w), 9):
        f.write('    ' + ', '.join(f'{v:.4f}f' for v in pos_w[i:i+9]) + ',\n')
    f.write('};\n')
    f.write(f'static const float s_cor4[{len(cor_w)}] = {{\n')
    for i in range(0, len(cor_w), 9):
        f.write('    ' + ', '.join(f'{v:.2f}f' for v in cor_w[i:i+9]) + ',\n')
    f.write('};\n')
    f.write(f'static const float s_st4[{len(st_w)}] = {{\n')
    for i in range(0, len(st_w), 6):
        f.write('    ' + ', '.join(f'{v:.4f}f' for v in st_w[i:i+6]) + ',\n')
    f.write('};\n\n')

    # Tabela g_ModelosIa
    f.write('const Ps2ModeloIa g_ModelosIa[5] = {\n')
    f.write(f'    {{ "bench01a", {len(bench_pos)//3}, s_pos0, s_cor0, s_st0, 256, s_tex0, s_clut0, 8 }},\n')
    f.write(f'    {{ "piso_estacao", {len(floor_pos)//3}, s_pos1, s_cor1, s_st1, 256, s_tex1, s_clut1, 8 }},\n')
    f.write(f'    {{ "police", {len(pos_i)//3}, s_pos2, s_cor2, s_st2, 256, s_police_tex, s_police_clut, 8 }},\n')
    f.write(f'    {{ "police_strike", {len(pos_s)//3}, s_pos3, s_cor3, s_st3, 256, s_police_tex, s_police_clut, 8 }},\n')
    f.write(f'    {{ "police_warn", {len(pos_w)//3}, s_pos4, s_cor4, s_st4, 256, s_police_tex, s_police_clut, 8 }},\n')
    f.write('};\n')
    f.write('const int g_ModelosIaCount = 5;\n')

print(f'modelos_ia.c gravado com sucesso em {out_c}!')
