# Where does the drawn bat pass, relative to the aim marker and the hit zone?
import math, sys
L=float(sys.argv[1])
def euler(x,y,z):
    # Unity Quaternion.Euler: rotates Z, then X, then Y (applied to vector: Ry*Rx*Rz*v)
    def Rz(a,v): c,s=math.cos(a),math.sin(a); return (c*v[0]-s*v[1], s*v[0]+c*v[1], v[2])
    def Rx(a,v): c,s=math.cos(a),math.sin(a); return (v[0], c*v[1]-s*v[2], s*v[1]+c*v[2])
    def Ry(a,v): c,s=math.cos(a),math.sin(a); return (c*v[0]+s*v[2], v[1], -s*v[0]+c*v[2])
    return lambda v: Ry(math.radians(y),Rx(math.radians(x),Rz(math.radians(z),v)))
grip=(-1.1125,float(sys.argv[2]),0.0)   # from aim marker
zone=(0.0,-0.1,0.0)
rotY=-2/3*math.pi; rotZ=-math.pi/6; down=True
lowest=-0.55*math.pi; step=math.pi/18; tip=math.pi/30; win=5/12*math.pi
best=None
print("step  rotY  rotZ  canHit  barrel-sweetspot(0.75L) rel. marker   closest point of bat axis to zone centre")
for i in range(40):
    if rotY>=math.pi/2: break
    if down and rotZ>lowest: rotZ-=tip
    else: down=False; rotZ+=tip
    rotY+=step
    can= -win<rotY<win
    R=euler(0,-math.degrees(rotY),math.degrees(rotZ))
    pts=[]
    for k in range(0,101):
        a=R((0,L*k/100,0)); pts.append((k/100,(grip[0]+a[0],grip[1]+a[1],grip[2]+a[2])))
    sw=[p for f,p in pts if abs(f-0.75)<1e-9][0]
    f,c=min(pts,key=lambda fp: math.dist(fp[1],zone))
    d=math.dist(c,zone)
    print(f"{i:3d} {math.degrees(rotY):6.0f} {math.degrees(rotZ):6.0f}  {'yes' if can else '   '}   ({sw[0]:+.2f},{sw[1]:+.2f},{sw[2]:+.2f})        {f:.2f}L at ({c[0]:+.2f},{c[1]:+.2f},{c[2]:+.2f}) dist {d:.2f}")
