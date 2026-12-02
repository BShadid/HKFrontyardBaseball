# A finished pitch's ball bouncing: grass bounces, rolling, and the fence.
import math
dt=1/60; G=-10; GY=-1.5; R=0.075; FLOOR=GY+R
CX=48-8*math.tan(math.pi/6); NX=72; NZ=64-48*math.cos(math.pi/6); FZ=72; TOP=6
def fence(before,p,v,ax,az,bx,bz,ev):
    dx,dz=bx-ax,bz-az; L=math.hypot(dx,dz); tx,tz=dx/L,dz/L; nx,nz=-tz,tx
    if nx*(-ax)+nz*(-az)<0: nx,nz=-nx,-nz
    along=(p[0]-ax)*tx+(p[2]-az)*tz
    if along<0 or along>L: return
    off=(p[0]-ax)*nx+(p[2]-az)*nz; offb=(before[0]-ax)*nx+(before[2]-az)*nz
    if off>R or offb<R-0.01: return
    into=v[0]*nx+v[2]*nz
    if into<0:
        ev.append('fence'); side=(v[0]*tx+v[2]*tz)*0.6; back=-into*0.3
        v[0]=nx*back+tx*side; v[2]=nz*back+tz*side
    p[0]+=nx*(R-off); p[2]+=nz*(R-off)
def settle(p,v,seconds=2.0):
    log=[]
    for i in range(int(seconds/dt)):
        ev=[]; v=[v[0],v[1]+G*dt,v[2]]; v=[x*0.99**dt for x in v]; q=[p[k]+v[k]*dt for k in range(3)]
        if q[1]<=FLOOR:
            q[1]=FLOOR
            if v[1]<-1.5: ev.append(f'bounce {-v[1]:.1f}'); v[1]=-v[1]*0.45; v[0]*=0.8; v[2]*=0.8
            else:
                v[1]=0; s=math.hypot(v[0],v[2])
                if s>0: k=max(0,s-3*dt)/s; v[0]*=k; v[2]*=k
        if q[1]<TOP:
            for seg in ((-NX,NZ,-CX,FZ),(-CX,FZ,CX,FZ),(CX,FZ,NX,NZ)): fence(p,q,v,*seg,ev)
        p=q
        if ev: log.append((round(i*dt,2),' '.join(ev),tuple(round(c,1) for c in p)))
    return p,v,log
for name,p,v in [('fence hit',[0,3,64],[5,2,60]),('landed mid-field',[-5,FLOOR,40],[-8,-12,55]),('short grounder',[2,FLOOR,5],[3,-6,54])]:
    end,vel,log=settle(p,v)
    print(name); [print('  ',e) for e in log[:8]]; print('   after 1 s / end:', tuple(round(c,1) for c in end), 'speed', round(math.hypot(vel[0],vel[2]),1))
