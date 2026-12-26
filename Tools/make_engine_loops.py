import aud,numpy as np,sys,os,wave,json
REC,OUT=sys.argv[-2:]
R=44100
cache={}
def load(n):
    if n not in cache:
        s=aud.Sound.file(f'{REC}/{n}.mp3'); r=s.specs[0]; d=s.data().astype(np.float64)
        d=d.mean(1) if n not in(669618,) else d[:,0]
        t=np.arange(int(len(d)*R/r))*r/R; cache[n]=np.interp(t,np.arange(len(d)),d) if r!=R else d
    return cache[n]
def track(x,lo,hi):
    k=8; w=np.hanning(4*k+1); w/=w.sum(); y=np.convolve(x,w,'same')[::k]; q=R/k; N=int(q*.36); H=int(q*.06)
    fs=np.linspace(lo,hi,220); cost=[]; tt=[]
    for a in range(0,max(1,len(y)-N),H):
        s=y[a:a+N]; s=(s-s.mean())*np.hanning(N); F=np.abs(np.fft.rfft(s,8*N))**.6; F-=np.median(F); g=np.arange(len(F))*q/(8*N)
        cost.append(sum(np.interp(fs*h,g,F)/h**.5 for h in range(1,7))); tt.append((a+N/2)/R*k)
    C=np.array(cost); C/=np.abs(C).max(1,keepdims=True); n=len(fs)
    D=(np.arange(n)[:,None]-np.arange(n)[None,:])**2*.004
    best=C[0]; back=[]
    for c in C[1:]:
        m=best[None,:]-D; b=m.argmax(1); back.append(b); best=c+m[np.arange(n),b]
    i=int(best.argmax()); p=[i]
    for b in back[::-1]: i=b[i]; p.append(i)
    f=fs[np.array(p[::-1])]; ker=np.hanning(7); ker/=ker.sum(); f=np.convolve(np.pad(f,3,'edge'),ker,'valid')
    return np.array(tt),f,C[np.arange(len(p)),p[::-1]].mean()
done={}
def flat(x,t,f,q,target):
    n=np.arange(len(x))/R; ft=np.interp(n,t,f)
    ph=np.concatenate([[0],np.cumsum(ft/R)])[:-1]                      # turns of the engine
    out=np.arange(0,ph[-1],target/R); pos=np.interp(out,ph,np.arange(len(x)))
    i=np.clip(pos.astype(int),1,len(x)-3); u=pos-i; a,b,c,d=x[i-1],x[i],x[i+1],x[i+2]
    y=b+.5*u*(c-a+u*(2*a-5*b+4*c-d+u*(3*(b-c)+d-a)))
    return y,q,f.min(),f.max()
def loop(y,secs,f):
    # level slowly, then join where both ends agree
    K=R//3; cs=np.cumsum(np.pad(y**2,(K//2+1,K-K//2-1),'edge')); cs=np.concatenate([[0],cs]); e=np.sqrt(np.maximum((cs[K:]-cs[:-K])[:len(y)]/K,0))+1e-6; y=y*np.clip(np.median(e)/e,.4,2.5)
    X=int(R*.22); L=min(int(secs*R),len(y)-X-1); a=y[:X]; P=int(R/f*4)
    best=max(range(max(X,L-P),L),key=lambda l:np.dot(a,y[l:l+X])/np.linalg.norm(y[l:l+X])) if True else L
    corr=np.dot(a,y[best:best+X])/np.linalg.norm(a)/np.linalg.norm(y[best:best+X])
    u=np.linspace(0,1,X); g=max(0,corr); norm=np.sqrt(u**2+(1-u)**2+2*u*(1-u)*g)
    z=y[:best].copy(); z[:X]=(a*u+y[best:best+X]*(1-u))/norm
    return z,corr
WANT=[(31,-10),(63,-2),(125,0),(250,1),(500,-1),(1000,-4),(2000,-9),(4000,-15),(8000,-24),(16000,-40)]
def eq(z,bands):
    # the balance one hears standing next to a car, whatever microphone it was; the car's own colour on top
    F=np.fft.rfft(z); g=np.fft.rfftfreq(len(z),1/R); P=np.abs(F)**2
    have=np.array([10*np.log10(P[(g>=c/2**.5)&(g<c*2**.5)].sum()+1e-9) for c,_ in WANT]); want=np.array([w for _,w in WANT],float)
    d=want-have; d-=np.median(d[1:7]); d=np.clip(d,-24,24); lg=np.log2(np.maximum(g,1))
    G=np.interp(lg,np.log2([c for c,_ in WANT]),d)+np.interp(lg,np.log2([b[0] for b in bands]),[b[1] for b in bands])*.8
    G[g<24]=-60; return np.fft.irfft(F*10**(G/20),len(z))
SRC={ # name:(file,t0,t1,lo,hi, rpm per Hz)
 'elA':(874840,2,9.5,27,33,30),'elB':(874840,17,24.5,27,33,30),'elC':(874840,33,40.5,27,33,30),'elD':(874840,46,53.5,27,33,30),
 'miniI':(669618,55,63.5,28,34,30),'miniJ':(669618,18,21.5,27,35,30),'ixI':(555319,11.6,14.0,21,28,30),'toyI':(768641,4.4,8.3,26,32,20),
 'v6I':(754777,1,9.5,31,37,20),'v6J':(754777,11,20.5,31,37,20),'porI':(113216,10,14.6,26,32,20),'v12I':(73748,13.2,17.6,30,36,20),
 'v8I':(651534,6.2,8.3,57,69,10),
 'ixA':(555319,5.4,9.4,33,90,30),'ixB':(555319,21.9,26.0,33,68,30),'miniA':(669618,40,50,38,50,30),'miniB':(669618,29,38,33,39,30),'miniC':(669618,90,96,38,48,30),
 'inA':(152661,10,13.6,24,33,60),'inB':(152661,16.8,21.2,29,37,60),'inC':(152661,7,8.7,30,38,60),'inD':(152661,22,25,26,31,60),
 'v6A':(754775,45,57,48,55,40),'v6B':(754775,67,77,31,42,40),'daA':(592413,48.5,53,49,57,30),'v12A':(73748,23,28.8,36,50,40),
}
CAR={ # idle src, idle rpm, load src, load rpm, loud, eq idle/load [(Hz,dB)...]
 'matiz':('v6I',860,'v6A',2300,.86,[(40,-9),(120,-2),(300,3),(1200,2),(6000,-3)]),
 'spark':('elB',900,'inA',2050,.82,[(40,-7),(150,0),(500,2),(2500,-1),(8000,-8)]),
 'nexia2':('miniI',850,'ixA',2000,1.0,[(40,-2),(110,3),(350,2),(1500,2),(6000,-1)]),
 'nexia3':('elC',810,'inD',1850,.86,[(40,-4),(200,1),(700,-1),(3000,-3),(8000,-6)]),
 'lacetti':('elA',800,'inA',1800,.94,[(40,-1),(130,2),(600,0),(2500,-2),(8000,-7)]),
 'gentra':('elD',780,'inB',2000,.92,[(40,0),(100,2),(400,-1),(1500,0),(6000,-5)]),
 'cobalt':('miniJ',820,'ixB',1700,.92,[(40,-3),(180,2),(900,1),(3000,0),(8000,-5)]),
 'onix':('v6J',840,'miniC',1600,.84,[(40,-6),(200,1),(800,0),(3000,-3),(8000,-9)]),
 'monza':('elB',760,'daA',1750,.86,[(40,-4),(140,1),(700,-1),(3000,-4),(8000,-9)]),
 'malibu1':('toyI',640,'v6B',1700,.94,[(40,0),(120,2),(500,-1),(2500,-4),(8000,-9)]),
 'malibu2':('elA',720,'daA',1600,1.0,[(40,2),(100,3),(400,0),(2000,-2),(8000,-7)]),
 'champion':('elC',860,'miniB',1300,.66,[(40,-4),(200,0),(800,-3),(3000,-7),(8000,-14)]),
 'chazor':('elD',900,'inD',1750,.64,[(40,-5),(150,1),(900,-4),(3000,-8),(8000,-14)]),
 'songplus':('toyI',690,'miniA',1500,.68,[(40,-2),(120,1),(800,-3),(3000,-6),(8000,-13)]),
 'mercedes_w221':('v8I',640,'v6A',1950,1.05,[(40,2),(90,3),(400,0),(2000,-3),(8000,-8)]),
 'mercedes_s':('porI',620,'v6B',1500,1.05,[(40,3),(90,2),(400,0),(2000,-3),(8000,-8)]),
 'maybach':('v12I',600,'v12A',1650,.88,[(40,2),(120,1),(500,-3),(2000,-7),(8000,-13)]),
 'phantom':('v6I',560,'v12A',1450,.80,[(40,3),(120,0),(500,-5),(2000,-9),(8000,-15)]),
 'aurus':('v12I',680,'v6B',1600,1.0,[(40,3),(100,3),(500,-2),(2000,-5),(8000,-10)]),
 'tahoe':('v8I',580,'v6A',1600,1.2,[(40,4),(80,5),(300,1),(1500,-1),(8000,-6)]),
 'bus':('miniI',650,'miniB',1000,1.1,[(40,4),(100,4),(400,1),(1500,1),(6000,0)]),
}
def make(name,src,rpm,secs,e):
    n,a,b,lo,hi,per=SRC[src]; target=rpm/per
    if src not in done: x=load(n)[int(a*R):int(b*R)]; done[src]=(x,)+track(x,lo,hi)
    y,q,f0,f1=flat(*done[src],target); z,c=loop(y,secs,target); z=eq(z,e); z-=z.mean()
    z*=.16/np.sqrt((z**2).mean()); z=np.where(np.abs(z)>.6,np.sign(z)*(.6+.35*np.tanh((np.abs(z)-.6)/.35)),z)
    with wave.open(f'{OUT}/{name}.wav','wb') as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(R); w.writeframes((z*32767).astype('<i2').tobytes())
    F=np.abs(np.fft.rfft(z))**2; g=np.fft.rfftfreq(len(z),1/R); s=F.sum()
    print('LOOP %-20s %-6s f %.0f-%.0f->%.0f shift x%.2f q%.2f seam %.2f len %.1f crest %.1f  <250Hz %d%% 250-2k %d%% >2k %d%%'%(name,src,f0,f1,target,target/((f0+f1)/2),q,c,len(z)/R,np.abs(z).max()/.16,100*F[g<250].sum()/s,100*F[(g>=250)&(g<2000)].sum()/s,100*F[g>=2000].sum()/s))
tab={}
for c,(i,ir,l,lr,loud,e) in CAR.items():
    make(c+'_idle',i,ir,6,e); make(c+'_load',l,lr,6,e); tab[c]=(ir,lr,loud)
json.dump(tab,open(f'{OUT}/../tab.json','w'))
# electric: the steadiest stretch of a drive
x=load(790750); H=R//2; m=20*np.log10(np.sqrt((x[:len(x)//H*H].reshape(-1,H)**2).mean(1))+1e-6); w=14
sc=[m[i:i+w].std()-.05*m[i:i+w].mean() for i in range(20,len(m)-w)]; i=int(np.argmin(sc))+20; print('LOOP id3 at %.0f s, %.0f dB, spread %.1f'%(i/2,m[i:i+w].mean(),m[i:i+w].std()))
z,c=loop(x[i*H:(i+w)*H],6,60); z=eq(z,[(40,-4),(200,0),(500,2),(3000,0)]); z*=.16/np.sqrt((z**2).mean())
with wave.open(f'{OUT}/leapmotor_idle.wav','wb') as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(R); w.writeframes((np.clip(z,-1,1)*32767).astype('<i2').tobytes())
# window motor
x=load(643127)[int(6.0*R):int(7.7*R)]; z,c=loop(x,1.4,78); z=eq(z,[(60,-12),(120,0),(8000,0)]); z*=.14/np.sqrt((z**2).mean())
with wave.open(f'{OUT}/../window.wav','wb') as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(R); w.writeframes((np.clip(z,-1,1)*32767).astype('<i2').tobytes())
print('LOOP window seam %.2f'%c)
