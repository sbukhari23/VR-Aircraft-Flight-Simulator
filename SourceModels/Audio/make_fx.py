"""Synthesised effect sounds and soft-sprite textures (numpy only, original)."""
import numpy as np, wave
from PIL import Image
A=r"C:\Users\Mustafa\VRFS\Assets\AeroSimVR\Audio"+"\\"; R=22050; g=np.random.default_rng(5)
def t(s): return np.arange(int(s*R))/R
def bp(x,lo,hi,roll=1.):
    f=np.fft.rfftfreq(len(x),1/R); X=np.fft.rfft(x); w=1/(1+(lo/np.maximum(f,1))**(4*roll))/(1+(f/hi)**(4*roll)); return np.fft.irfft(X*w,len(x))
def n(s): return g.standard_normal(int(s*R))
def out(name,x,peak=.9):
    x=x/np.abs(x).max()*peak; w=wave.open(A+name+".wav","wb"); w.setnchannels(1); w.setsampwidth(2); w.setframerate(R); w.writeframes((x*32767).astype("<i2").tobytes()); w.close()
def loop(x,s=.25):
    k=int(s*R); f=np.linspace(0,1,k); y=x[:-k].copy(); y[:k]=y[:k]*np.sqrt(f)+x[-k:]*np.sqrt(1-f); return y
T=t(1.0); burst=np.exp(-((T*50)%1)*3.2); out("fx_gun",bp(n(1.0),70,2600)*burst+.5*np.sin(2*np.pi*50*T)*burst)
T=t(.5); out("fx_lock",np.sin(2*np.pi*1180*T)+.3*np.sin(2*np.pi*2360*T),.6)
T=t(1.0); out("fx_seek",(np.sign(np.sin(2*np.pi*310*T))*.5+.4*bp(n(1.),200,900))*(.55+.45*np.sin(2*np.pi*8*T)),.5)
T=t(.4); out("fx_missile_warning",np.sin(2*np.pi*np.where(T<.2,1560,1130)*T)*np.where((T%.2)<.15,1,0),.7)
T=t(.7); out("fx_flare",bp(n(.7),150,5000)*np.exp(-T*9)+.6*np.sin(2*np.pi*95*T)*np.exp(-T*16),.8)
T=t(3.); out("fx_explosion_near",np.tanh(3*(bp(n(3.),25,1900)*np.exp(-T*2.2)+2.2*np.sin(2*np.pi*(42*T-5*T*T))*np.exp(-T*2.6))))
T=t(5.); out("fx_explosion_far",bp(n(5.),18,230)*(1-np.exp(-T*14))*np.exp(-T*.95)*(1+.4*np.sin(2*np.pi*3.1*T)))
T=t(2.6); out("fx_missile_launch",bp(n(2.6),120,4200)*np.exp(-T*1.7)*(1-np.exp(-T*30))+.7*bp(n(2.6),30,160)*np.exp(-T*1.4)*6)
for i,(a,b) in enumerate(((.05,.55),(.4,.42))):
    s=8.; T=t(s); env=np.zeros_like(T)
    for k in range(9): c=a+k*g.uniform(.25,.75); env+=np.where(T>c,np.exp(-(T-c)*g.uniform(1.2,3.)),0)*g.uniform(.35,1)*np.exp(-k*b*.4)
    out("fx_thunder%d"%(i+1),bp(n(s),16,320)*env+.35*bp(n(s),300,3000)*np.exp(-np.maximum(T-a,0)*7)*(T>a)*(1.-i*.8))
x=n(4.25); T=t(4.25); out("fx_afterburner",loop((bp(x,28,420)*5+bp(x,400,2600)*.7)*(1+.25*bp(n(4.25),5,22)/bp(n(4.25),5,22).std()*.5)),.85)
x=n(5.25); out("fx_rain",loop(bp(x,900,7000)*(1+.5*(g.random(len(x))>.9992)*0)+bp((g.random(len(x))>.9985)*g.standard_normal(len(x))*30,1200,6000)),.7)
x=n(8.5); T=t(8.5); out("fx_wind",loop(bp(x,90,700)*(1+.5*np.sin(2*np.pi*T/8.25*2)+.3*np.sin(2*np.pi*T/8.25*5)),.25),.8)
T=t(.09); out("ui_click",np.sin(2*np.pi*900*T)*np.exp(-T*60),.5)
D=r"C:\Users\Mustafa\VRFS\Assets\AeroSimVR\Art\Effects"; import os; os.makedirs(D,exist_ok=True)
def field(N,beta,cut=1):
    f=np.hypot(np.fft.fftfreq(N,1/N)[:,None],np.fft.rfftfreq(N,1/N)[None]); f[0,0]=1; a=np.fft.irfft2(np.fft.rfft2(g.standard_normal((N,N)))*np.where(f<cut,0,f**-beta),s=(N,N)); return (a-a.mean())/a.std()
N=128; y,x=np.mgrid[-1:1:N*1j,-1:1:N*1j]; r=np.hypot(x,y)
def save(name,rgb,a): Image.fromarray((np.dstack([rgb]*3+[a])*255).clip(0,255).astype(np.uint8),"RGBA").save(D+"\\"+name+".png")
save("FX_Glow",np.ones((N,N)),np.clip(1-r,0,1)**2.2)
q=field(N,1.7); puff=np.clip((1-r*1.08)*1.9+.32*q*np.clip(1.1-r,0,1),0,1); save("FX_Smoke",np.clip(.78+.16*q-.18*y,0,1),puff*np.clip((1-r)*4,0,1))
q=field(512,1.55,2); Image.fromarray(np.dstack([np.clip(127+48*v,0,255).astype(np.uint8) for v in (q,field(512,1.2,8),field(512,.6,20))]),"RGB").save(D+r"\FX_CloudNoise.png")
print("ok")
