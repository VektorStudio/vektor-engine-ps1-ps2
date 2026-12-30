import os
import math

# Low-poly Cat Generator (Toro Inoue style: stylized head, cute prism/cylinder body, stick legs, ears)
# Target: ~300-500 polys per character, textured with the generated texture atlas.

class ObjBuilder:
    def __init__(self):
        self.vertices = []
        self.uvs = []
        self.normals = []
        self.faces = []

    def add_vertex(self, x, y, z):
        self.vertices.append((round(x, 4), round(y, 4), round(z, 4)))
        return len(self.vertices)

    def add_uv(self, u, v):
        self.uvs.append((round(u, 4), round(v, 4)))
        return len(self.uvs)

    def add_normal(self, nx, ny, nz):
        self.normals.append((round(nx, 4), round(ny, 4), round(nz, 4)))
        return len(self.normals)

    def add_face(self, v_idx_list, vt_idx_list, vn_idx_list=None):
        if vn_idx_list is None:
            vn_idx_list = [1] * len(v_idx_list)
        # Triangulate if quad
        if len(v_idx_list) == 4:
            self.faces.append([(v_idx_list[0], vt_idx_list[0], vn_idx_list[0]),
                               (v_idx_list[1], vt_idx_list[1], vn_idx_list[1]),
                               (v_idx_list[2], vt_idx_list[2], vn_idx_list[2])])
            self.faces.append([(v_idx_list[0], vt_idx_list[0], vn_idx_list[0]),
                               (v_idx_list[2], vt_idx_list[2], vn_idx_list[2]),
                               (v_idx_list[3], vt_idx_list[3], vn_idx_list[3])])
        elif len(v_idx_list) == 3:
            self.faces.append([(v_idx_list[0], vt_idx_list[0], vn_idx_list[0]),
                               (v_idx_list[1], vt_idx_list[1], vn_idx_list[1]),
                               (v_idx_list[2], vt_idx_list[2], vn_idx_list[2])])

    def add_box(self, cx, cy, cz, sx, sy, sz, uv_rect):
        # uv_rect = (u0, v0, u1, v1)
        u0, v0, u1, v1 = uv_rect
        hx, hy, hz = sx / 2.0, sy / 2.0, sz / 2.0
        
        # 8 vertices
        # Front face (+z)
        v1 = self.add_vertex(cx - hx, cy - hy, cz + hz)
        v2 = self.add_vertex(cx + hx, cy - hy, cz + hz)
        v3 = self.add_vertex(cx + hx, cy + hy, cz + hz)
        v4 = self.add_vertex(cx - hx, cy + hy, cz + hz)
        # Back face (-z)
        v5 = self.add_vertex(cx - hx, cy - hy, cz - hz)
        v6 = self.add_vertex(cx + hx, cy - hy, cz - hz)
        v7 = self.add_vertex(cx + hx, cy + hy, cz - hz)
        v8 = self.add_vertex(cx - hx, cy + hy, cz - hz)

        # UVs
        t1 = self.add_uv(u0, v0)
        t2 = self.add_uv(u1, v0)
        t3 = self.add_uv(u1, v1)
        t4 = self.add_uv(u0, v1)

        # Normals
        n_front = self.add_normal(0, 0, 1)
        n_back = self.add_normal(0, 0, -1)
        n_top = self.add_normal(0, 1, 0)
        n_bottom = self.add_normal(0, -1, 0)
        n_left = self.add_normal(-1, 0, 0)
        n_right = self.add_normal(1, 0, 0)

        # Front (v1, v2, v3, v4)
        self.add_face([v1, v2, v3, v4], [t1, t2, t3, t4], [n_front]*4)
        # Back (v6, v5, v8, v7)
        self.add_face([v6, v5, v8, v7], [t2, t1, t4, t3], [n_back]*4)
        # Top (v4, v3, v7, v8)
        self.add_face([v4, v3, v7, v8], [t4, t3, t3, t4], [n_top]*4)
        # Bottom (v5, v6, v2, v1)
        self.add_face([v5, v6, v2, v1], [t1, t2, t2, t1], [n_bottom]*4)
        # Right (v2, v6, v7, v3)
        self.add_face([v2, v6, v7, v3], [t1, t2, t3, t4], [n_right]*4)
        # Left (v5, v1, v4, v8)
        self.add_face([v5, v1, v4, v8], [t1, t2, t3, t4], [n_left]*4)

    def add_cylinder(self, cx, cy, cz, radius, height, segments, uv_rect):
        u0, v0, u1, v1 = uv_rect
        top_y = cy + height / 2.0
        bot_y = cy - height / 2.0
        bot_ring = []
        top_ring = []
        for i in range(segments):
            angle = 2.0 * math.pi * i / segments
            x = cx + radius * math.cos(angle)
            z = cz + radius * math.sin(angle)
            bot_ring.append(self.add_vertex(x, bot_y, z))
            top_ring.append(self.add_vertex(x, top_y, z))

        # Side quads
        n_dummy = self.add_normal(0, 0, 1)
        for i in range(segments):
            ni = (i + 1) % segments
            u_a = u0 + (u1 - u0) * (i / segments)
            u_b = u0 + (u1 - u0) * ((i + 1) / segments)
            t1 = self.add_uv(u_a, v0)
            t2 = self.add_uv(u_b, v0)
            t3 = self.add_uv(u_b, v1)
            t4 = self.add_uv(u_a, v1)
            self.add_face([bot_ring[i], bot_ring[ni], top_ring[ni], top_ring[i]],
                          [t1, t2, t3, t4], [n_dummy]*4)

        # Caps
        v_top_center = self.add_vertex(cx, top_y, cz)
        v_bot_center = self.add_vertex(cx, bot_y, cz)
        t_center = self.add_uv((u0+u1)/2, (v0+v1)/2)
        n_up = self.add_normal(0, 1, 0)
        n_dn = self.add_normal(0, -1, 0)
        for i in range(segments):
            ni = (i + 1) % segments
            self.add_face([v_top_center, top_ring[i], top_ring[ni]],
                          [t_center, t_center, t_center], [n_up]*3)
            self.add_face([v_bot_center, bot_ring[ni], bot_ring[i]],
                          [t_center, t_center, t_center], [n_dn]*3)

    def add_ear_pyramid(self, cx, cy, cz, base_w, base_d, height, uv_rect):
        # Pyramid for cat ears
        u0, v0, u1, v1 = uv_rect
        hw, hd = base_w / 2.0, base_d / 2.0
        v1 = self.add_vertex(cx - hw, cy, cz - hd)
        v2 = self.add_vertex(cx + hw, cy, cz - hd)
        v3 = self.add_vertex(cx + hw, cy, cz + hd)
        v4 = self.add_vertex(cx - hw, cy, cz + hd)
        v_tip = self.add_vertex(cx, cy + height, cz)

        t1 = self.add_uv(u0, v0)
        t2 = self.add_uv(u1, v0)
        t_tip = self.add_uv((u0 + u1)/2, v1)
        n = self.add_normal(0, 1, 0)

        # 4 triangular faces
        self.add_face([v4, v3, v_tip], [t1, t2, t_tip], [n]*3) # front
        self.add_face([v2, v1, v_tip], [t1, t2, t_tip], [n]*3) # back
        self.add_face([v1, v4, v_tip], [t1, t2, t_tip], [n]*3) # left
        self.add_face([v3, v2, v_tip], [t1, t2, t_tip], [n]*3) # right

    def export(self, filepath, mtl_name, material_name):
        with open(filepath, 'w') as f:
            f.write(f"# Wavefront OBJ - PS2 Style Low-Poly Cat\n")
            f.write(f"mtllib {mtl_name}\n")
            f.write(f"o CatCharacter\n\n")

            for v in self.vertices:
                f.write(f"v {v[0]} {v[1]} {v[2]}\n")
            f.write("\n")

            for vt in self.uvs:
                f.write(f"vt {vt[0]} {vt[1]}\n")
            f.write("\n")

            for vn in self.normals:
                f.write(f"vn {vn[0]} {vn[1]} {vn[2]}\n")
            f.write("\n")

            f.write(f"usemtl {material_name}\n")
            f.write("s 1\n")
            for face in self.faces:
                f.write("f " + " ".join([f"{idx[0]}/{idx[1]}/{idx[2]}" for idx in face]) + "\n")

def write_mtl(filepath, mat_name, tex_filename):
    with open(filepath, 'w') as f:
        f.write(f"newmtl {mat_name}\n")
        f.write("Ka 1.000 1.000 1.000\n")
        f.write("Kd 1.000 1.000 1.000\n")
        f.write("Ks 0.000 0.000 0.000\n")
        f.write("d 1.0\n")
        f.write("illum 1\n")
        f.write(f"map_Kd {tex_filename}\n")

# Build the 3 characters
def build_all():
    # Character 1: Lemon Cat
    # UV coordinates for atlas (256x256):
    # Head Front: [0.0, 0.5] to [0.5, 1.0] in OpenGL UV space (y inverted)
    # in standard OBJ UV: (0, 0.5) to (0.5, 1.0)
    b1 = ObjBuilder()
    # Head: large cute rounded box / wide prism
    b1.add_box(0, 1.4, 0, 1.3, 0.95, 0.9, (0.0, 0.5, 0.5, 1.0))
    # Ears (Left & Right)
    b1.add_ear_pyramid(-0.45, 1.85, 0, 0.35, 0.35, 0.65, (0.75, 0.5, 1.0, 0.75))
    b1.add_ear_pyramid(0.45, 1.85, 0, 0.35, 0.35, 0.65, (0.75, 0.5, 1.0, 0.75))
    # Torso
    b1.add_cylinder(0, 0.65, 0, 0.28, 0.6, 8, (0.5, 0.75, 0.75, 1.0))
    # Legs
    b1.add_cylinder(-0.2, 0.18, 0, 0.09, 0.4, 6, (0.5, 0.5, 0.75, 0.75))
    b1.add_cylinder(0.2, 0.18, 0, 0.09, 0.4, 6, (0.5, 0.5, 0.75, 0.75))
    # Arms
    b1.add_cylinder(-0.35, 0.65, 0.1, 0.07, 0.35, 6, (0.5, 0.5, 0.75, 0.75))
    b1.add_cylinder(0.35, 0.65, 0.1, 0.07, 0.35, 6, (0.5, 0.5, 0.75, 0.75))
    # Tail
    b1.add_cylinder(0, 0.45, -0.35, 0.06, 0.4, 6, (0.5, 0.5, 0.75, 0.75))
    # Accessory: Lemon Slice held in hand / pedestal
    b1.add_cylinder(0.55, 0.75, 0.2, 0.22, 0.06, 8, (0.75, 0.75, 1.0, 1.0))
    
    b1.export('assets/models_cat/cat1_lemon.obj', 'cat1_lemon.mtl', 'Mat_Cat1_Lemon')
    write_mtl('assets/models_cat/cat1_lemon.mtl', 'Mat_Cat1_Lemon', 'cat1_lemon_atlas.png')

    # Character 2: Cabbage/Vegetable Cat
    b2 = ObjBuilder()
    b2.add_box(0, 1.4, 0, 1.25, 0.95, 0.85, (0.0, 0.5, 0.5, 1.0))
    b2.add_ear_pyramid(-0.45, 1.85, 0, 0.35, 0.35, 0.65, (0.75, 0.5, 1.0, 0.75))
    b2.add_ear_pyramid(0.45, 1.85, 0, 0.35, 0.35, 0.65, (0.75, 0.5, 1.0, 0.75))
    b2.add_cylinder(0, 0.65, 0, 0.28, 0.6, 8, (0.5, 0.75, 0.75, 1.0))
    b2.add_cylinder(-0.2, 0.18, 0, 0.09, 0.4, 6, (0.5, 0.5, 0.75, 0.75))
    b2.add_cylinder(0.2, 0.18, 0, 0.09, 0.4, 6, (0.5, 0.5, 0.75, 0.75))
    b2.add_cylinder(-0.35, 0.65, 0.1, 0.07, 0.35, 6, (0.5, 0.5, 0.75, 0.75))
    b2.add_cylinder(0.35, 0.65, 0.1, 0.07, 0.35, 6, (0.5, 0.5, 0.75, 0.75))
    # Accessory: Cabbage Head in hand
    b2.add_box(-0.35, 0.3, 0.25, 0.35, 0.35, 0.35, (0.75, 0.75, 1.0, 1.0))
    
    b2.export('assets/models_cat/cat2_cabbage.obj', 'cat2_cabbage.mtl', 'Mat_Cat2_Cabbage')
    write_mtl('assets/models_cat/cat2_cabbage.mtl', 'Mat_Cat2_Cabbage', 'cat2_cabbage_atlas.png')

    # Character 3: Fish-eye / Black & White Cat
    b3 = ObjBuilder()
    b3.add_box(0, 1.4, 0, 1.35, 0.95, 0.85, (0.0, 0.5, 0.5, 1.0))
    b3.add_ear_pyramid(-0.5, 1.85, 0, 0.35, 0.35, 0.7, (0.75, 0.5, 1.0, 0.75))
    b3.add_ear_pyramid(0.5, 1.85, 0, 0.35, 0.35, 0.7, (0.75, 0.5, 1.0, 0.75))
    b3.add_cylinder(0, 0.65, 0, 0.25, 0.6, 8, (0.5, 0.75, 0.75, 1.0))
    b3.add_cylinder(-0.18, 0.18, 0, 0.08, 0.4, 6, (0.5, 0.5, 0.75, 0.75))
    b3.add_cylinder(0.18, 0.18, 0, 0.08, 0.4, 6, (0.5, 0.5, 0.75, 0.75))
    b3.add_cylinder(-0.32, 0.65, 0.1, 0.07, 0.35, 6, (0.5, 0.5, 0.75, 0.75))
    b3.add_cylinder(0.32, 0.65, 0.1, 0.07, 0.35, 6, (0.5, 0.5, 0.75, 0.75))
    # Distinctive tail curved up (made of small cylinder segments)
    b3.add_cylinder(-0.35, 0.8, -0.2, 0.08, 0.5, 6, (0.75, 0.75, 1.0, 1.0))
    
    b3.export('assets/models_cat/cat3_fish.obj', 'cat3_fish.mtl', 'Mat_Cat3_Fish')
    write_mtl('assets/models_cat/cat3_fish.mtl', 'Mat_Cat3_Fish', 'cat3_fish_atlas.png')

    print("All 3 Low-Poly OBJ models generated successfully!")

if __name__ == '__main__':
    build_all()
