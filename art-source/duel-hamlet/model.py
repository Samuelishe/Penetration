"""Original low-poly rural buildings, farm props and early vehicles for the R4 duel."""
import math
from pathlib import Path
import random
import sys

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "art-source"))
from vehicle_modeling import Geometry, Model, X, Y, Z, export_fbx, material

OUT = ROOT / "Assets/Penetration/Art/DuelHamlet"
PALETTE = {
    "Chalk": (194, 176, 141), "Sage": (139, 151, 115), "Ochre": (180, 135, 91),
    "Limestone": (144, 137, 119), "StoneMoss": (120, 122, 96), "StoneWarm": (163, 149, 118),
    "Tile": (114, 66, 48), "Slate": (78, 85, 84), "Timber": (98, 68, 43),
    "Pine": (156, 113, 72), "Glass": (51, 63, 61), "Iron": (57, 61, 59),
    "Rubber": (45, 43, 39), "Cream": (198, 171, 122), "Oxide": (128, 55, 45),
    "Blue": (61, 85, 102), "Green": (82, 99, 71), "Straw": (198, 156, 73),
    "StrawTips": (218, 179, 97), "Cord": (101, 77, 39)
}


def bevel_block(g, center, size, m, bevel=.11):
    x, y, z = center
    hx, hy, hz = (d / 2 for d in size)
    b = min(hx, hy, hz) * bevel
    ring = ((-hx+b, -hy), (hx-b, -hy), (hx, -hy+b), (hx, hy-b),
            (hx-b, hy), (-hx+b, hy), (-hx, hy-b), (-hx, -hy+b))
    g.loft([[(x+u, y+v, z+dz) for u, v in ring] for dz in (-hz, hz)], m)


def gable(g, width, length, eave, rise, m):
    for side in (-1, 1):
        panel = Vector((side * width / 2, 0, -rise))
        frame = (panel.normalized() * side, Y, (panel.normalized() * side).cross(Y))
        g.box((side * width / 4, 0, eave + rise / 2),
              (panel.length + .22, length + .47, .16), m, frame)


def house(model, root, wall, roofing, width, length, chimney):
    g = Geometry()
    g.box((0, 0, .21), (width + .12, length + .12, .48), P["Limestone"])
    g.box((0, 0, 1.56), (width, length, 2.57), P[wall])
    footprint = [(x, -length / 2, z) for x, z in
                 ((-width/2, 2.79), (width/2, 2.79), (0, 4.13))]
    g.plate(footprint, (0, length, 0), P[wall])
    gable(g, width + .23, length, 2.79, 1.43, P[roofing])
    g.box((chimney, -.60, 3.77), (.49, .52, 1.27), P["Limestone"])
    g.box((chimney, -.60, 4.44), (.62, .65, .15), P["StoneWarm"])
    for side in (-1, 1):
        front = side * (length / 2 + .032)
        for x in (-width * .31, width * .31):
            g.box((x, front, 1.62), (.94, .09, .91), P["Timber"])
            g.box((x, front + side * .05, 1.63), (.71, .038, .72), P["Glass"])
            g.box((x, front + side * .076, 1.63), (.06, .018, .71), P["Cream"])
            g.box((x, front + side * .077, 1.65), (.70, .02, .065), P["Cream"])
            g.box((x, front + side * .088, 1.19), (1.04, .25, .12), P["Limestone"])
            for shutter in (-1, 1):
                g.box((x + shutter * .59, front + side * .026, 1.64),
                      (.22, .095, .84), P["Sage"] if wall != "Sage" else P["Pine"])
        g.box((.16, front, 1.02), (1.06, .12, 1.94), P["Timber"])
        g.box((.16, front + side * .071, .93), (.83, .06, 1.69), P["Pine"])
        g.box((.16, front + side * .22, .14), (1.15, .48, .26), P["StoneWarm"])
        g.pin((.45, front + side*.05, .94), (.45, front + side*.125, .94), .035, P["Iron"], 8)
    for side in (-1, 1):
        x = side * (width / 2+.035)
        g.box((x, -.82, 1.71), (.12, .91, .75), P["Timber"])
        g.box((x+side*.065, -.82, 1.71), (.03, .70, .56), P["Glass"])
        g.box((x+side*.082, -.82, 1.71), (.025, .065, .56), P["Cream"])
    model.add("House masonry and joinery", root, geometry=g)


def barn(model, root):
    walls = Geometry()
    for side in (-1, 1):
        x = side * 5.32
        for index in range(37):
            y = (index - 18) * .41
            height = 4.15 + .075 * math.sin(index * 1.7)
            walls.box((x, y, .63 + height / 2), (.24, .402, height),
                      P["Pine"] if index % 4 == 1 else P["Timber"])
        walls.box((x, 0, .3), (.45, 15.46, .7), P["Limestone"])
        for y in (-6.85, -3.75, 0, 3.75, 6.85):
            walls.box((x - side*.20, y, 2.35), (.40, .34, 4.68), P["Pine"])
    for direction in (-1, 1):
        y = direction * 7.57
        for side in (-1, 1):
            for index in range(7):
                x = side * (2.98 + index * .37)
                walls.box((x, y, 2.29), (.366, .26, 4.63),
                          P["Pine"] if index % 3 == 0 else P["Timber"])
            walls.box((side*2.81, y, 1.9), (.22, .36, 3.7), P["Pine"])
            leaf = Geometry()
            leaf.box((side*3.57, y + direction*.25, 1.74), (1.38, .15, 3.45), P["Pine"])
            leaf.beam((side*2.93, y + direction*.36, .22), (side*4.21, y + direction*.36, 3.27),
                      .14, .085, P["Timber"])
            model.add(f"Open gate {side} {direction}", root, geometry=leaf)
        walls.box((0, y, 4.20), (5.70, .30, .94), P["Timber"])
        outline = [(-5.45, y, 4.61), (5.45, y, 4.61), (0, y, 6.28)]
        walls.plate(outline, (0, -direction*.20, 0), P["Timber"])
        walls.box((0, y + direction * .02, 5.07), (1.12, .24, .48), P["Pine"])
        walls.box((0, y + direction * .15, 5.08), (.93, .018, .31), P["Glass"])
    model.add("Barn perimeter", root, geometry=walls)
    roof = Geometry()
    gable(roof, 11.35, 15.65, 4.60, 1.78, P["Tile"])
    roof.pin((0, -8.05, 6.39), (0, 8.05, 6.39), .13, P["Tile"], 8)
    model.add("Roof", root, geometry=roof)
    rafters = Geometry()
    for y in (-6.3, -3.1, 0, 3.1, 6.3):
        rafters.box((0, y, 4.38), (10.36, .24, .24), P["Pine"])
        for side in (-1, 1):
            rafters.beam((side*5.19, y, 4.51), (0, y, 6.10), .18, .19, P["Pine"], Y)
            rafters.beam((side*2.4, y, 4.51), (0, y, 5.9), .13, .15, P["Timber"], Y)
    model.add("Interior trusses", root, geometry=rafters)


def masonry(model, root, high):
    g = Geometry()
    rng = random.Random(177 + high)
    rows = 5 if high else 3
    for row in range(rows):
        for col in range(7 + (row % 2)):
            n = 7 + row % 2
            x = ((col + .5) / n - .5) * 5.04
            bevel_block(g, (x, rng.uniform(-.07, .07), .18 + .35 * row),
                        (5.1/n, .73-rng.random()*.13, .38), P[rng.choice(
                            ("Limestone", "StoneWarm", "Limestone", "StoneMoss"))], .32)
    for index in range(7):
        bevel_block(g, ((index-3)*.74, 0, .18 + .35*rows), (.75, .78, .26),
                    P["StoneWarm" if index%3 else "StoneMoss"], .46)
    model.add("Dry stone masonry", root, geometry=g)


def well(model, root):
    g = Geometry()
    for row in range(3):
        for i in range(13):
            a = (i + .5 * (row % 2)) * math.tau / 13
            across = Vector((-math.sin(a), math.cos(a), 0))
            depth = Z.cross(across)
            g.box((math.cos(a)*.71, math.sin(a)*.71, .17+.245*row),
                  (.36, .40, .25), P["Limestone" if (i+row)%3 else "StoneMoss"], (across,depth,Z))
    g.turn((0,0,.68),Z,[(0,.9),(.11,.91),(.11,.51),(0,.51),(-.68,.51)],
           P["StoneWarm"], 14, False, False)
    for side in (-1,1):
        g.box((side*.80,0,1.48),(.15,.15,2.97),P["Timber"])
    gable(g,2.1,1.68,2.53,.57,P["Slate"])
    g.pin((-.89,0,1.91),(.89,0,1.91),.082,P["Pine"],10)
    g.pin((0,0,1.9),(0,0,1.22),.026,P["Cord"],8)
    g.turn((0,0,1.02),Z,[(0,.13),(.27,.19),(.27,.153),(.035,.105)],P["Timber"],10,False,False)
    model.add("Well curb and lifting frame",root,geometry=g)


def crate(model, root):
    g = Geometry()
    for side in (-1,1):
        # По два самостоятельных фрагмента достаточно для читаемого разрушения.
        panel=Geometry()
        for index in range(4):
            panel.box((side*.48, (index-1.5)*.25, .51),(.12,.247,1.0),P["Pine"])
        for y in (-.37,.37):
            panel.box((side*.56,y,.52),(.13,.13,1.04),P["Timber"])
        for x in (-.31,0,.31):
            panel.box((x + side*.02,side*.48,.47),(.31,.12,.92),P["Pine"])
        panel.beam((-.45,side*.55,.11),(.45,side*.55,.91),.16,.07,P["Timber"],Y)
        for index in range(2):
            panel.box((side*(.13+index*.246),0,1.025),(.246,1.04,.11),P["Pine"])
        model.add(f"CrateHalf{side}",root,origin=(side*.27,0,.50),geometry=panel)


def hay(model, root):
    rng=random.Random(82)
    for side in (-1,1):
        g=Geometry()
        x=side*.42
        g.turn((x,0,0),Z,[(.015,.71),(.24,.80),(.77,.74),(1.18,.51),(1.34,.27)],
               P["Straw"],11,False)
        for j in range(11):
            a=rng.random()*math.tau
            height=rng.uniform(.20,1.17)
            r=.76 if height < .77 else .68- (height-.77)*.53
            p=Vector((x+r*math.cos(a),r*math.sin(a),height))
            g.add([p,p+Vector((.047,0,.028)),
                   p+Vector((.09*math.cos(a),.09*math.sin(a),.17))],[(0,1,2)],P["StrawTips"])
        g.turn((x,0,0),Z,[(.36,.786),(.385,.783)],P["Cord"],11,False,False)
        model.add(f"HayBundle{side}",root,origin=(x,0,.63),geometry=g)


def vehicle(model, root, kind, finish):
    g=Geometry()
    tractor=kind=="Tractor"
    length=3.10 if tractor else 3.65
    width=1.43 if tractor else 1.60
    g.box((0,0,.61),(width*.78,length,.17),P["Iron"])
    for axle in (-1,1):
        road= (length*.34)*axle
        rad= .72 if tractor and axle==-1 else .41 if tractor else .45
        tread=.32 if tractor and axle==-1 else .16
        hubz=rad+.025
        g.pin((-width*.55,road,hubz),(width*.55,road,hubz),.081,P["Iron"],8)
        for side in (-1,1):
            x=side*width*.50
            g.turn((x,road,hubz),X,[(-tread/2,rad*.87),(-tread*.35,rad),(tread*.35,rad),
                                    (tread/2,rad*.87),(tread/2,rad*.72),(-tread/2,rad*.72)],
                   P["Iron"] if tractor else P["Rubber"],16,False,False)
            for spoke in range(8):
                a=spoke*math.tau/8
                g.pin((x,road,hubz),(x,road+rad*.78*math.cos(a),hubz+rad*.78*math.sin(a)),
                      .035 if tractor else .023,P["Pine"],6)
            g.pin((x-tread*.66,road,hubz),(x+tread*.66,road,hubz),.11,P["Iron"],10)
            if tractor:
                for lug in range(12):
                    a=lug*math.tau/12
                    radial=Vector((0,math.cos(a),math.sin(a)))
                    g.box(Vector((x,road,hubz))+radial*rad,(tread,.10,.11),P["Iron"],(X,radial.cross(X),radial))
            else:
                g.box((x,road,hubz+rad+.043),(.31,.91,.12),P[finish])
    g.box((0,length*.265,.87),(.91,length*.42,.52),P[finish])
    g.box((0,length*.483,.88),(.87,.11,.63),P["Iron"])
    for i in range(8):
        g.box(((i-3.5)*.082,length*.503,.88),(.021,.025,.46),P["Cream"])
    for side in (-1,1):
        g.pin((side*.48,length*.41,1.07),(side*.48,length*.50,1.07),.12,P["Iron"],10)
        g.pin((side*.48,length*.50,1.07),(side*.48,length*.509,1.07),.097,P["Cream"],10)
    g.box((0,-length*.29,.85),(1.06,length*.38,.43),P[finish])
    g.box((0,-.45,1.03),(.88,.44,.14),P["Timber"])
    g.box((0,-.65,1.19),(.9,.14,.40),P["Timber"])
    g.pin((.2,-.06,.88),(.2,-.24,1.42),.041,P["Iron"],8)
    g.turn((.2,-.24,1.42),Vector((0,-.4,1)),[(-.025,.20),(.025,.20),(.025,.168),(-.025,.168)],
           P["Timber"],12,False,False)
    if tractor:
        g.pin((-.28,.70,.89),(-.28,.70,1.82),.095,P["Iron"],10)
        g.pin((-.28,.70,1.82),(-.28,.70,1.89),.129,P["Iron"],10)
    else:
        g.box((0,.0,1.54),(1.14,.072,.59),P["Iron"])
        g.box((0,.046,1.55),(1.03,.034,.49),P["Glass"])
        if kind=="Delivery":
            g.box((0,-.97,1.26),(1.32,1.56,1.16),P["Pine"])
            gable(g,1.43,1.59,1.83,.19,P["Slate"])
        if kind=="Tourer":
            for x in (-.55,.55):
                g.pin((x,-1.34,.84),(x,-1.26,1.95),.038,P["Iron"],6)
                g.pin((x,-.31,.96),(x,-.23,1.95),.038,P["Iron"],6)
            g.box((0,-.76,1.96),(1.28,1.43,.15),P["Slate"])
    model.add("Chassis body and fittings",root,geometry=g)


def straw_texture():
    rng=random.Random(193)
    size=128
    pixels=[]
    grain=[rng.random() for _ in range(size)]
    for y in range(size):
        for x in range(size):
            strand=grain[(x + int(2*math.sin(y/11)) + y//28) % size]
            v=.37 + .46*strand + .065*rng.random()
            pixels.extend((v, v*.85, v*.53, 1))
    image=bpy.data.images.new("HamletStraw",size,size,alpha=False)
    image.pixels.foreach_set(pixels)
    image.filepath_raw=str(OUT / "HamletStraw.png")
    image.file_format="PNG"
    image.save()


def write(name, make):
    collection=bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(collection)
    model=Model(collection)
    root=model.add(name)
    make(model,root)
    bpy.ops.object.select_all(action="DESELECT")
    for obj in collection.objects:
        obj.select_set(True)
    export_fbx(collection,OUT/"Models"/f"{name}.fbx")


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    (OUT/"Models").mkdir(parents=True,exist_ok=True)
    global P
    P={key:material(key,rgb,0,.88) for key,rgb in PALETTE.items()}
    straw_texture()
    write("HouseChalk",lambda m,r:house(m,r,"Chalk","Tile",5.1,6.35,-1.3))
    write("HouseSage",lambda m,r:house(m,r,"Sage","Slate",6.25,5.35,1.75))
    write("HouseOchre",lambda m,r:house(m,r,"Ochre","Tile",4.85,7.25,1.2))
    write("ThroughBarn",barn)
    write("Well",well)
    write("StoneWallLow",lambda m,r:masonry(m,r,False))
    write("StoneWallHigh",lambda m,r:masonry(m,r,True))
    write("HayStack",hay)
    write("WoodCrate",crate)
    write("FarmTractor",lambda m,r:vehicle(m,r,"Tractor","Green"))
    write("MotorTourer",lambda m,r:vehicle(m,r,"Tourer","Blue"))
    write("MotorDelivery",lambda m,r:vehicle(m,r,"Delivery","Green"))
    write("MotorRunabout",lambda m,r:vehicle(m,r,"Runabout","Oxide"))


if __name__=="__main__":
    main()
