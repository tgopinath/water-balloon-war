# Water Balloon War — waterpark props (own work, BANIANTREEE).
# Run headless:  Blender -b --factory-startup -P Blender/build_waterpark.py
# Output: Assets/Art/Textures/WB_Palette.png, Assets/Art/Environments/Waterpark/*.fbx, Assets/Art/Props/Waterpark/*.fbx
# Style: flat-colour low poly on one 4x4 palette atlas (bright cartoon waterpark), one material per model.
# Axes: Blender Z up; "north" = +Y (the slide tower's stairs), "south" = -Y (its slide exits). Origins at the base centre.
import bpy, os, math, random
import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
TEX = os.path.join(ROOT, "Assets/Art/Textures")
ENV = os.path.join(ROOT, "Assets/Art/Environments/Waterpark")
PROPS = os.path.join(ROOT, "Assets/Art/Props/Waterpark")

PALETTE = [
    "F7F4EC", "F2E3C2", "E9C98B", "5FD3E8", "2F8BE6", "1E4F9C", "E8453C", "B3261E",
    "F7C531", "F58A2A", "5DBB46", "F27BB0", "C07A3A", "7A4524", "A9B2BA", "3A3F4A",
]
WHITE, CREAM, SAND, AQUA, BLUE, NAVY, RED, DRED, YELLOW, ORANGE, GREEN, PINK, WOOD, DWOOD, GREY, DARK = range(16)
GRID = 4
report = {}


def make_palette():
    size = 128
    img = bpy.data.images.new("WB_Palette", size, size, alpha=False)
    px = np.zeros((size, size, 4), dtype=np.float32); px[..., 3] = 1
    cell = size // GRID
    for i, hexc in enumerate(PALETTE):
        r, g, b = (int(hexc[k:k + 2], 16) / 255 for k in (0, 2, 4))
        cx, cy = i % GRID, i // GRID
        y0 = size - (cy + 1) * cell
        px[y0:y0 + cell, cx * cell:(cx + 1) * cell, :3] = (r, g, b)
    img.pixels = px.ravel().tolist()
    img.filepath_raw = os.path.join(TEX, "WB_Palette.png"); img.file_format = "PNG"; img.save()
    return img


def cell_uv(i):
    cx, cy = i % GRID, i // GRID
    return ((cx + 0.5) / GRID, 1.0 - (cy + 0.5) / GRID)


def material(img):
    m = bpy.data.materials.new("WB_Palette"); m.use_nodes = True
    nt = m.node_tree; bsdf = nt.nodes.get("Principled BSDF")
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = img; t.interpolation = "Closest"
    nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
    return m


def colour(o, idx):
    """Whole object one palette colour (idx int) or per face (idx = function(poly) -> int)."""
    me = o.data
    if not me.uv_layers: me.uv_layers.new(name="UVMap")
    uv = me.uv_layers.active.data
    for p in me.polygons:
        c = idx(p) if callable(idx) else idx
        u, v = cell_uv(c)
        for li in p.loop_indices: uv[li].uv = (u, v)
    return o


def prim(kind, idx, loc=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1), bevel=0.0, **kw):
    ops = {"cube": bpy.ops.mesh.primitive_cube_add, "cyl": bpy.ops.mesh.primitive_cylinder_add,
           "sphere": bpy.ops.mesh.primitive_uv_sphere_add, "ico": bpy.ops.mesh.primitive_ico_sphere_add,
           "cone": bpy.ops.mesh.primitive_cone_add, "torus": bpy.ops.mesh.primitive_torus_add}
    ops[kind](location=loc, rotation=rot, **kw)
    o = bpy.context.active_object; o.scale = scale
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    if bevel > 0:
        mod = o.modifiers.new("b", "BEVEL"); mod.width = bevel; mod.segments = 2; mod.limit_method = "ANGLE"
        bpy.ops.object.modifier_apply(modifier=mod.name)
    colour(o, idx)
    return o


def box(idx, x0, y0, z0, x1, y1, z1, bevel=0.0):
    return prim("cube", idx, loc=((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), scale=((x1 - x0) / 2, (y1 - y0) / 2, (z1 - z0) / 2), bevel=bevel)


def stripes(o, a, b, n, axis="angle"):
    """Alternate two colours around the object's vertical axis (umbrellas, rings, balls)."""
    def pick(p):
        c = p.center
        ang = math.atan2(c.y, c.x) % (2 * math.pi)
        return a if int(ang / (2 * math.pi) * n) % 2 == 0 else b
    return colour(o, pick)


def join(parts, name, M):
    for p in parts:
        p.data.materials.clear(); p.data.materials.append(M)
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts: p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    if len(parts) > 1: bpy.ops.object.join()
    o = bpy.context.active_object; o.name = name; o.data.name = name
    bpy.context.scene.cursor.location = (0, 0, 0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    bpy.ops.object.shade_flat()
    return o


def tri_count(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


def export(folder, name, o):
    bpy.ops.object.select_all(action="DESELECT"); o.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(folder, name + ".fbx"), use_selection=True, object_types={"MESH"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True,
        axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_mesh_modifiers=True,
        path_mode="STRIP", embed_textures=False, add_leaf_bones=False)
    report[name] = tri_count(o)


def fresh():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    return material(make_palette())


def build(folder, name, fn):
    M = fresh()
    parts = fn()
    o = join(parts, name, M)
    export(folder, name, o)


# ------------------------------------------------------------------ models
def slide_tower():
    """Castle-style slide tower: 4.4 m body, platform at z=4, corner turrets with flags, stairs north (+Y), two slide gaps south (-Y)."""
    P = []
    H, R = 4.0, 2.2
    P.append(box(CREAM, -R, -R, 0, R, R, H - 0.15, bevel=0.04))
    P.append(box(BLUE, -R - 0.05, -R - 0.05, H - 0.55, R + 0.05, R + 0.05, H - 0.3))             # trim band
    P.append(box(YELLOW, -R - 0.2, -R - 0.2, H - 0.15, R + 0.2, R + 0.2, H))                       # platform deck
    P.append(box(AQUA, -R + 0.1, -R + 0.1, H, R - 0.1, R - 0.1, H + 0.01))                         # wet deck tiles
    for sx in (-1, 1):                                                                              # arched "gates" painted on the sides
        P.append(box(NAVY, sx * (R + 0.01) - 0.01, -0.6, 0, sx * (R + 0.01) + 0.01, 0.6, 1.6))
        P.append(prim("cyl", NAVY, loc=(sx * (R + 0.01), 0, 1.6), rot=(0, math.pi / 2, 0), vertices=10, radius=0.6, depth=0.02))
    P.append(box(NAVY, -0.6, -R - 0.02, 0, 0.6, -R + 0.02, 1.6))
    P.append(prim("cyl", NAVY, loc=(0, -R - 0.01, 1.6), rot=(math.pi / 2, 0, 0), vertices=10, radius=0.6, depth=0.02))
    # merlons along the platform edge, gaps at the slide starts (south, x=±1.25) and the stairs (north, centre)
    m = 0.42
    for side in ("S", "N", "W", "E"):
        for k in range(9):
            t = -R + 0.25 + k * (2 * R - 0.5) / 8
            if side == "S" and abs(abs(t) - 1.25) < 0.62: continue
            if side == "N" and abs(t) < 0.95: continue
            if abs(t) > R - 0.6: continue  # turret corners
            x, y = (t, -R) if side == "S" else (t, R) if side == "N" else (-R, t) if side == "W" else (R, t)
            P.append(box(WHITE if k % 2 else CREAM, x - m / 2, y - m / 2, H, x + m / 2, y + m / 2, H + 0.5, bevel=0.03))
    # turrets: striped towers with cone roofs and flags
    flag_cols = [RED, BLUE, YELLOW, PINK]
    for i, (sx, sy) in enumerate([(-1, -1), (1, -1), (1, 1), (-1, 1)]):
        x, y = sx * R, sy * R
        t = prim("cyl", WHITE, loc=(x, y, (H + 1.6) / 2), vertices=12, radius=0.62, depth=H + 1.6)
        P.append(colour(t, RED))
        for z in (0.9, 2.3, 3.7):
            P.append(prim("cyl", WHITE, loc=(x, y, z), vertices=12, radius=0.66, depth=0.28))
        P.append(prim("cone", BLUE if i % 2 else RED, loc=(x, y, H + 1.6 + 0.8), vertices=12, radius1=0.85, radius2=0.0, depth=1.6))
        P.append(prim("cyl", GREY, loc=(x, y, H + 3.1), vertices=6, radius=0.035, depth=1.4))
        fl = prim("cone", flag_cols[i], loc=(x + 0.35, y, H + 3.55), rot=(0, math.pi / 2, 0), vertices=3, radius1=0.25, radius2=0.0, depth=0.7)
        P.append(fl)
        for z in (1.4, 3.0):  # windows
            P.append(box(NAVY, x - 0.2 + sx * 0.0, y + sy * 0.6, z, x + 0.2, y + sy * 0.63, z + 0.45))
    # stairs north: 16 steps from the deck (z=4) down to the ground at y = R + 8, with rails
    run, steps, w = 8.0, 16, 0.9
    for s in range(steps):
        y0 = R + s * run / steps; y1 = y0 + run / steps
        top = H - s * H / steps
        P.append(box(WOOD if s % 2 else ORANGE, -w, y0, 0 if s > 12 else top - 0.35, w, y1, top))
    if True:
        P.append(box(CREAM, -w, R, 0, w, R + run * 0.8, 0.3))  # plinth under the low end
    for sx in (-1, 1):
        for s in range(0, steps + 1, 4):
            y = R + s * run / steps; top = H - s * H / steps
            P.append(box(WHITE, sx * (w + 0.06) - 0.05, y - 0.05, max(0, top - 0.3), sx * (w + 0.06) + 0.05, y + 0.05, top + 0.9))
        ang = math.atan2(H, run)
        rail = prim("cube", BLUE, loc=(sx * (w + 0.06), R + run / 2, H / 2 + 0.85), rot=(-ang, 0, 0), scale=(0.05, math.hypot(run, H) / 2, 0.05))
        P.append(rail)
    # banner over the stairs
    P.append(box(RED, -1.0, R + 0.02, H + 0.55, 1.0, R + 0.08, H + 0.95))
    return P


def umbrella(c1, c2):
    def fn():
        P = [prim("cyl", WHITE, loc=(0, 0, 1.15), vertices=8, radius=0.04, depth=2.3),
             prim("cyl", GREY, loc=(0, 0, 0.06), vertices=10, radius=0.32, depth=0.12)]
        can = prim("cone", c1, loc=(0, 0, 2.2), vertices=16, radius1=1.45, radius2=0.08, depth=0.55)
        stripes(can, c1, c2, 8); P.append(can)
        rim = prim("cyl", c1, loc=(0, 0, 1.93), vertices=16, radius=1.47, depth=0.06); stripes(rim, c1, c2, 8); P.append(rim)
        P.append(prim("sphere", c1, loc=(0, 0, 2.5), segments=8, ring_count=4, radius=0.09))
        return P
    return fn


def lounger(c):
    def fn():
        P = []
        for x in (-0.85, 0.85):
            for y in (-0.28, 0.28):
                P.append(box(WHITE, x - 0.04, y - 0.04, 0, x + 0.04, y + 0.04, 0.3))
        P.append(box(WHITE, -0.95, -0.34, 0.28, 0.95, 0.34, 0.36))
        for k in range(6):  # striped cushion
            x0 = -0.92 + k * 0.22
            P.append(box(c if k % 2 == 0 else WHITE, x0, -0.31, 0.36, x0 + 0.22, 0.31, 0.44, bevel=0.015))
        back = prim("cube", c, loc=(0.62, 0, 0.62), rot=(0, math.radians(-50), 0), scale=(0.36, 0.31, 0.05), bevel=0.015)
        P.append(back)
        P.append(box(WHITE, 0.82, -0.3, 0.3, 0.86, 0.3, 0.75))
        P.append(prim("cyl", YELLOW, loc=(-0.6, 0, 0.47), rot=(math.pi / 2, 0, 0), vertices=8, radius=0.05, depth=0.5))  # rolled towel
        return P
    return fn


def refill_station(c, c2):
    def fn():
        P = [box(GREY, -0.95, -0.95, 0, 0.95, 0.95, 0.18, bevel=0.03),
             box(WHITE, -0.9, -0.9, 0.18, 0.9, 0.9, 0.24)]
        tank = prim("cyl", c, loc=(0, 0.1, 1.15), vertices=16, radius=0.68, depth=1.8)
        P.append(tank)
        for z in (0.75, 1.6):
            P.append(prim("cyl", WHITE, loc=(0, 0.1, z), vertices=16, radius=0.71, depth=0.14))
        P.append(prim("sphere", c2, loc=(0, 0.1, 2.05), segments=16, ring_count=6, radius=0.68, scale=(1, 1, 0.45)))
        P.append(prim("cyl", AQUA, loc=(0, 0.1, 2.38), vertices=8, radius=0.14, depth=0.16))   # water gauge cap
        for x in (-0.38, 0.38):  # taps facing south (-Y)
            P.append(prim("cyl", GREY, loc=(x, -0.55, 0.95), rot=(math.pi / 2, 0, 0), vertices=8, radius=0.07, depth=0.4))
            P.append(prim("cyl", YELLOW, loc=(x, -0.72, 1.07), vertices=8, radius=0.06, depth=0.18))
            P.append(prim("cone", AQUA, loc=(x, -0.74, 0.65), vertices=8, radius1=0.12, radius2=0.04, depth=0.5))  # water stream
        P.append(prim("torus", GREEN, loc=(0.75, 0.55, 0.32), major_radius=0.22, minor_radius=0.05, major_segments=10, minor_segments=5))  # hose coil
        # crate of ready balloons
        P.append(box(WOOD, -0.9, -0.95, 0.24, -0.35, -0.45, 0.6, bevel=0.02))
        random.seed(7)
        for k in range(6):
            P.append(prim("sphere", [c, c2, YELLOW, PINK, GREEN, ORANGE][k], loc=(-0.78 + (k % 3) * 0.17, -0.83 + (k // 3) * 0.2, 0.68),
                          segments=8, ring_count=5, radius=0.1, scale=(1, 1, 1.15)))
        # sign: balloon emblem
        P.append(box(GREY, 0.7, -0.7, 0.24, 0.76, -0.64, 2.2))
        P.append(box(WHITE, 0.45, -0.72, 1.75, 1.0, -0.66, 2.35, bevel=0.02))
        P.append(prim("sphere", c, loc=(0.73, -0.74, 2.07), segments=8, ring_count=5, radius=0.17, scale=(1, 0.3, 1.15)))
        return P
    return fn


def balloon():
    P = [prim("sphere", WHITE, loc=(0, 0, 0), segments=12, ring_count=8, radius=0.2, scale=(1, 1, 1.18)),
         prim("cone", WHITE, loc=(0, 0, -0.25), vertices=6, radius1=0.05, radius2=0.02, depth=0.08)]
    return P


def bucket():
    P = []
    b = prim("cone", YELLOW, loc=(0, 0, 0.3), vertices=16, radius1=0.32, radius2=0.42, depth=0.6)
    colour(b, lambda p: ORANGE if p.center.z > 0.5 or p.center.z < 0.08 else YELLOW)
    P.append(b)
    P.append(prim("cyl", AQUA, loc=(0, 0, 0.56), vertices=16, radius=0.39, depth=0.03))
    P.append(prim("torus", GREY, loc=(0, 0, 0.6), rot=(math.pi / 2, 0, 0), major_radius=0.4, minor_radius=0.025, major_segments=16, minor_segments=4))
    for k in range(5):  # water sloshing over the rim
        a = k / 5 * 2 * math.pi
        P.append(prim("sphere", AQUA, loc=(math.cos(a) * 0.3, math.sin(a) * 0.3, 0.64), segments=6, ring_count=4, radius=0.08))
    return P


def fountain():
    P = []
    basin = prim("cyl", WHITE, loc=(0, 0, 0.25), vertices=20, radius=1.5, depth=0.5)
    P.append(basin)
    P.append(prim("cyl", AQUA, loc=(0, 0, 0.47), vertices=20, radius=1.36, depth=0.04))
    P.append(prim("cyl", CREAM, loc=(0, 0, 0.9), vertices=10, radius=0.22, depth=1.3))
    P.append(prim("cone", WHITE, loc=(0, 0, 1.55), vertices=16, radius1=0.25, radius2=0.8, depth=0.3))
    P.append(prim("cyl", AQUA, loc=(0, 0, 1.69), vertices=16, radius=0.72, depth=0.03))
    P.append(prim("cyl", CREAM, loc=(0, 0, 1.95), vertices=8, radius=0.12, depth=0.6))
    P.append(prim("cone", WHITE, loc=(0, 0, 2.3), vertices=12, radius1=0.12, radius2=0.42, depth=0.2))
    P.append(prim("sphere", BLUE, loc=(0, 0, 2.5), segments=8, ring_count=5, radius=0.14))
    for k in range(8):  # falling water sheets
        a = k / 8 * 2 * math.pi
        P.append(prim("cone", AQUA, loc=(math.cos(a) * 0.85, math.sin(a) * 0.85, 1.05), vertices=5, radius1=0.12, radius2=0.04, depth=1.0))
    return P


def jet_nozzle():
    return [prim("cyl", GREY, loc=(0, 0, 0.03), vertices=16, radius=0.55, depth=0.06),
            prim("torus", YELLOW, loc=(0, 0, 0.06), major_radius=0.62, minor_radius=0.06, major_segments=16, minor_segments=4),
            prim("cyl", DARK, loc=(0, 0, 0.065), vertices=10, radius=0.25, depth=0.02),
            prim("cyl", BLUE, loc=(0, 0, 0.07), vertices=6, radius=0.08, depth=0.04)]


def swim_ring(c):
    def fn():
        t = prim("torus", c, loc=(0, 0, 0), major_radius=0.45, minor_radius=0.14, major_segments=16, minor_segments=8)
        stripes(t, c, WHITE, 8)
        return [t]
    return fn


def lifeguard_chair():
    P = []
    for x in (-0.45, 0.45):
        for y in (-0.35, 0.35):
            P.append(prim("cube", WHITE, loc=(x * 0.85, y * 0.85, 1.0), rot=(math.radians(-6 * (1 if y > 0 else -1)), math.radians(6 * (1 if x > 0 else -1)), 0), scale=(0.05, 0.05, 1.0)))
    for z in (0.5, 1.0):  # ladder rungs (south)
        P.append(box(WHITE, -0.42, -0.36, z, 0.42, -0.3, z + 0.05))
    P.append(box(RED, -0.5, -0.4, 1.95, 0.5, 0.4, 2.05))
    P.append(box(RED, -0.5, 0.32, 2.05, 0.5, 0.4, 2.75))
    P.append(box(WHITE, -0.5, 0.31, 2.4, 0.5, 0.42, 2.5))
    P.append(prim("cyl", WHITE, loc=(0.45, 0.35, 3.1), vertices=6, radius=0.03, depth=1.4))
    can = prim("cone", RED, loc=(0.45, 0.35, 3.75), vertices=10, radius1=0.8, radius2=0.05, depth=0.35)
    stripes(can, RED, WHITE, 10); P.append(can)
    ring = prim("torus", RED, loc=(0, -0.45, 1.4), rot=(math.pi / 2, 0, 0), major_radius=0.25, minor_radius=0.07, major_segments=12, minor_segments=5)
    stripes(ring, RED, WHITE, 4)
    return P + [ring]


def snack_hut():
    P = [box(WOOD, -1.6, -1.0, 0, 1.6, 1.0, 1.1, bevel=0.03),
         box(DWOOD, -1.7, -1.1, 1.05, 1.7, 1.1, 1.2),
         box(YELLOW, -1.6, -1.02, 0.3, 1.6, -0.98, 0.42)]
    for x in (-1.5, 1.5):
        for y in (-0.9, 0.9):
            P.append(prim("cyl", DWOOD, loc=(x, y, 1.6), vertices=6, radius=0.08, depth=1.0))
    roof = prim("cone", SAND, loc=(0, 0, 2.55), vertices=4, rot=(0, 0, math.pi / 4), radius1=2.6, radius2=0.0, depth=1.2)
    colour(roof, lambda p: SAND if int((p.center.z) / 0.3) % 2 else YELLOW)
    P.append(roof)
    P.append(box(BLUE, -1.0, -1.12, 1.25, 1.0, -1.08, 1.6))   # sign board
    for k, c in enumerate([RED, YELLOW, PINK, GREEN]):       # drinks on the counter
        P.append(prim("cyl", c, loc=(-1.1 + k * 0.7, -0.6, 1.33), vertices=8, radius=0.09, depth=0.25))
    return P


def beach_ball():
    b = prim("sphere", WHITE, loc=(0, 0, 0.35), segments=12, ring_count=8, radius=0.35)
    cols = [RED, WHITE, BLUE, WHITE, YELLOW, WHITE]
    colour(b, lambda p: cols[int((math.atan2(p.center.y, p.center.x) % (2 * math.pi)) / (2 * math.pi) * 6) % 6])
    return [b]


def spray_arch():
    """Half-ring pipe arch (stands in the XZ plane) with spray nozzles."""
    bpy.ops.mesh.primitive_torus_add(location=(0, 0, 0), major_radius=1.6, minor_radius=0.12, major_segments=20, minor_segments=6)
    a = bpy.context.active_object
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="DESELECT"); bpy.ops.object.mode_set(mode="OBJECT")
    for v in a.data.vertices: v.select = v.co.y < -0.05
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.delete(type="VERT"); bpy.ops.object.mode_set(mode="OBJECT")
    a.rotation_euler = (math.pi / 2, 0, 0)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    colour(a, lambda p: YELLOW if int((math.atan2(p.center.z, p.center.x) + 4) / 0.4) % 2 else BLUE)
    P = [a]
    for k in range(5):
        ang = math.pi * (k + 1) / 6
        P.append(prim("cyl", GREY, loc=(math.cos(ang) * 1.45, 0, math.sin(ang) * 1.45), rot=(0, math.pi / 2 - ang, 0), vertices=6, radius=0.06, depth=0.15))
    for x in (-1.6, 1.6):
        P.append(prim("cyl", GREY, loc=(x, 0, 0.05), vertices=10, radius=0.22, depth=0.1))
    return P


def team_flag(c):
    def fn():
        P = [prim("cyl", WHITE, loc=(0, 0, 1.6), vertices=8, radius=0.05, depth=3.2),
             prim("cyl", GREY, loc=(0, 0, 0.08), vertices=10, radius=0.3, depth=0.16),
             prim("sphere", YELLOW, loc=(0, 0, 3.25), segments=8, ring_count=4, radius=0.1)]
        flag = box(c, 0.05, -0.03, 2.15, 1.35, 0.03, 3.05)
        P.append(flag)
        P.append(box(WHITE, 0.05, -0.035, 2.5, 1.35, 0.035, 2.68))
        P.append(prim("sphere", WHITE, loc=(0.7, -0.05, 2.6), segments=8, ring_count=5, radius=0.18, scale=(1, 0.3, 1.15)))  # balloon emblem
        return P
    return fn


def planter():
    P = [box(CREAM, -0.9, -0.4, 0, 0.9, 0.4, 0.55, bevel=0.03), box(DWOOD, -0.82, -0.32, 0.5, 0.82, 0.32, 0.56)]
    random.seed(3)
    for k in range(4):
        P.append(prim("ico", GREEN, loc=(-0.6 + k * 0.4, random.uniform(-0.08, 0.08), 0.75), subdivisions=1, radius=0.32))
    for k in range(3):
        P.append(prim("sphere", [PINK, YELLOW, RED][k], loc=(-0.4 + k * 0.4, -0.22, 0.95), segments=6, ring_count=4, radius=0.07))
    return P


def duck():
    return [prim("sphere", YELLOW, loc=(0, 0, 0.25), segments=12, ring_count=8, radius=0.45, scale=(1.2, 0.9, 0.6)),
            prim("sphere", YELLOW, loc=(0.4, 0, 0.62), segments=10, ring_count=6, radius=0.25),
            prim("cone", ORANGE, loc=(0.68, 0, 0.6), rot=(0, math.pi / 2, 0), vertices=6, radius1=0.1, radius2=0.02, depth=0.2),
            prim("sphere", DARK, loc=(0.58, 0.12, 0.7), segments=6, ring_count=4, radius=0.04),
            prim("sphere", DARK, loc=(0.58, -0.12, 0.7), segments=6, ring_count=4, radius=0.04),
            prim("cone", YELLOW, loc=(-0.55, 0, 0.42), rot=(0, -math.pi / 3, 0), vertices=6, radius1=0.16, radius2=0.0, depth=0.3)]


def deck_fence():
    """One 2 m section of white picket pool fence (along X)."""
    P = [box(WHITE, -1.0, -0.04, 0.25, 1.0, 0.04, 0.32), box(WHITE, -1.0, -0.04, 0.75, 1.0, 0.04, 0.82)]
    for k in range(6):
        x = -0.9 + k * 0.36
        P.append(box(WHITE, x - 0.05, -0.05, 0, x + 0.05, 0.05, 0.95))
        P.append(prim("cone", WHITE, loc=(x, 0, 1.0), rot=(math.pi / 2, 0, 0), vertices=4, radius1=0.07, radius2=0.0, depth=0.1))
    return P


os.makedirs(TEX, exist_ok=True); os.makedirs(ENV, exist_ok=True); os.makedirs(PROPS, exist_ok=True)
build(ENV, "WB_SlideTower", slide_tower)
build(ENV, "WB_SnackHut", snack_hut)
build(ENV, "WB_Fountain", fountain)
build(ENV, "WB_DeckFence", deck_fence)
build(PROPS, "WB_RefillStation_Blue", refill_station(BLUE, NAVY))
build(PROPS, "WB_RefillStation_Red", refill_station(RED, DRED))
for nm, a, b in (("Red", RED, WHITE), ("Blue", BLUE, WHITE), ("Yellow", YELLOW, ORANGE)):
    build(PROPS, "WB_Umbrella_" + nm, umbrella(a, b))
for nm, c in (("Red", RED), ("Blue", BLUE), ("Yellow", YELLOW)):
    build(PROPS, "WB_Lounger_" + nm, lounger(c))
for nm, c in (("Red", RED), ("Blue", BLUE), ("Yellow", YELLOW), ("Pink", PINK), ("Green", GREEN)):
    build(PROPS, "WB_SwimRing_" + nm, swim_ring(c))
build(PROPS, "WB_Balloon", balloon)
build(PROPS, "WB_Bucket", bucket)
build(PROPS, "WB_JetNozzle", jet_nozzle)
build(PROPS, "WB_LifeguardChair", lifeguard_chair)
build(PROPS, "WB_BeachBall", beach_ball)
build(PROPS, "WB_SprayArch", spray_arch)
build(PROPS, "WB_Planter", planter)
build(PROPS, "WB_Duck", duck)
build(PROPS, "WB_TeamFlag_Blue", team_flag(BLUE))
build(PROPS, "WB_TeamFlag_Red", team_flag(RED))

print("[WB] Blender export (triangles):")
for k, v in report.items(): print(f"  {k}: {v}")
