# Where the drawn bat's barrel lands on screen, step by step, for a given lowest tip and grip height.
import math, sys
L=1.6; lowest=math.radians(float(sys.argv[1])); gy=float(sys.argv[2])
cam_d=24-21.45   # camera to aim plane
def R(y,z,v):
    c,s=math.cos(z),math.sin(z); v=(c*v[0]-s*v[1], s*v[0]+c*v[1], v[2])
    c,s=math.cos(y),math.sin(y); return (c*v[0]+s*v[2], v[1], -s*v[0]+c*v[2])
def scr(p): d=cam_d+p[2]; return (p[0]/d*cam_d, p[1]/d*cam_d)  # in marker-plane units
rotY=-2/3*math.pi; rotZ=-math.pi/6; down=True; step=math.pi/18; tip=math.pi/30
print(" rotY  rotZ   sweet spot (screen x,y)   tip (screen x,y)   closest to zone")
for i in range(25):
    if rotY>=math.pi/2: break
    if down and rotZ>lowest: rotZ-=tip
    else: down=False; rotZ+=tip
    rotY+=step
    pts=[]
    for k in range(101):
        a=R(-rotY,rotZ,(0,L*k/100,0)); pts.append((-1.1125+a[0],gy+a[1],a[2]))
    sw=scr(pts[70]); tp=scr(pts[100])
    dz=min(math.dist(p,(0,-0.1,0)) for p in pts)
    if -90<=math.degrees(rotY)<=60:
        print(f"{math.degrees(rotY):5.0f} {math.degrees(rotZ):5.0f}   ({sw[0]:+.2f},{sw[1]:+.2f})          ({tp[0]:+.2f},{tp[1]:+.2f})      {dz:.2f}")
