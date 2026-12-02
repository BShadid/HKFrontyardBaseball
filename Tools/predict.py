import math, random
dt=1/60; G=-10; GY=-1.5; R=0.075
RestY=-2*math.pi/3; RestZ=-math.pi/6; EndY=math.pi/2; LowZ=-7*math.pi/12; Win=5*math.pi/12
def advance(p,v):
    v=[v[0],v[1]+G*dt,v[2]]; v=[x*(0.99**dt) for x in v]; p=[p[i]+v[i]*dt for i in range(3)]
    if p[1]<=GY+R:
        p[1]=GY+R; v[1]=max(v[1],0); s=math.hypot(v[0],v[2])
        if s>0: k=max(0,s-3*dt)/s; v[0]*=k; v[2]*=k
    return p,v
def over(p,v): return p[2]>64 or abs(v[2])<20 or (p[1]<-0.3 and (p[2]<-25 or v[2]>0))
def classify(p,v):
    if p[2]>64: return 'HR' if p[1]>5.5 else 'Fence'
    if p[2]<-25: return 'Caught'
    return 'InField'
def predict(p,v):
    for _ in range(1800):
        p,v=advance(p,v)
        if over(p,v): return classify(p,v)
    return 'InField'
def run(seed, aim, swing_step):
    rnd=random.Random(seed); p=[0,3,10]; v=[rnd.random()/4-0.125,5+rnd.random()/3,-((rnd.random()-0.5)+22)]
    rotY=RestY; sw=False; canHit=False; headed=None; done=False
    for step in range(900):
        if step==swing_step: sw=True
        bz=[aim[0],aim[1]-0.1,-21.45]; d=[p[i]-bz[i] for i in range(3)]
        if canHit and math.hypot(d[0],d[1])<0.175 and abs(d[2])<0.45:
            v=[-(p[2]-bz[2])*50,(p[1]-bz[1])*100,math.cos(math.pi*(p[0]-bz[0]))*75]
            headed=predict(p,v)=='HR'
        p,v=advance(p,v)
        if sw:
            if rotY<EndY: rotY+=math.pi/18; canHit=-Win<rotY<Win
            else: sw=False
        if over(p,v): return headed, classify(p,v)
    return headed,'none'
from collections import Counter
agree=Counter(); outcomes=Counter()
rng=random.Random(7)
for t in range(4000):
    seed=rng.randrange(10**6); aim=(rng.uniform(-0.15,0.15), rng.uniform(-0.3,0.4)); s=rng.randrange(70,95)
    headed,end=run(seed,aim,s)
    outcomes[end]+=1
    if headed is not None: agree[(headed, end=='HR')]+=1
print('outcomes', dict(outcomes))
print('prediction vs result (predicted HR, was HR):', dict(agree))
