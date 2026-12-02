# Old vs new end-of-pitch rule for hit balls: old ends a forward-moving ball once it's below y -0.3
# (1.1 above the grass); new ends it when it reaches the grass.
import math, random
exec(open('predict.py').read().split('from collections')[0])
FLOOR=GY+R
def over_new(p,v): return p[2]>64 or abs(v[2])<20 or (p[1]<-0.3 and p[2]<-25) or (p[1]<=FLOOR+1e-4 and v[2]>0)
def run2(seed, aim, s, rule):
    global over
    over = rule
    return run(seed, aim, s)
old_over = over
from collections import Counter
c_old=Counter(); c_new=Counter(); vanish=0; hits=0; changed=Counter()
rng=random.Random(11)
for t in range(6000):
    seed=rng.randrange(10**6); aim=(rng.uniform(-0.5,0.5), rng.uniform(-0.5,0.5)); s=rng.randrange(70,95)
    h1,e1=run2(seed,aim,s,old_over); h2,e2=run2(seed,aim,s,over_new)
    c_old[e1]+=1; c_new[e2]+=1
    if h1 is not None:
        hits+=1
        if e1!=e2: changed[(e1,e2)]+=1
print('old', dict(c_old)); print('new', dict(c_new)); print('hits', hits, 'changed', dict(changed))

# How the old rule ended hit balls that didn't leave the park: height when they vanished, frames after the hit
def flight(p,v,rule):
    for i in range(1800):
        p,v=advance(p,v)
        if rule(p,v): return i+1,p
    return None,p
air=0; frames=[]; total=0; ground_frames=[]
rng=random.Random(5)
for t in range(20000):
    bz=[rng.uniform(-0.5,0.5), rng.uniform(-0.6,0.4), -21.45]
    p=[bz[0]+rng.uniform(-0.2,0.2), bz[1]+rng.uniform(-0.17,0.17), bz[2]+rng.uniform(-0.4,0.4)]
    if math.hypot(p[0]-bz[0],p[1]-bz[1])>0.175: continue
    v=[-(p[2]-bz[2])*50,(p[1]-bz[1])*100,math.cos(math.pi*(p[0]-bz[0]))*75]
    n,q=flight(p,v,old_over)
    if q[2]>64: continue
    total+=1
    if q[1]>FLOOR+0.01: air+=1; frames.append(n)
frames.sort()
print(f'hit balls ending in the park: {total}; vanished in mid-air: {air} ({100*air/total:.0f}%)')
print('frames from hit to vanishing: min', frames[0], 'median', frames[len(frames)//2], 'max', frames[-1])
