"""Band-limited, compressed, noisy radio sound for the generated speech; writes Audio/Radio/*.wav for Unity."""
import glob, os, json, wave, numpy as np
D=r"D:\AeroSimVR\02_Models\Audio"; O=r"C:\Users\Mustafa\VRFS\Assets\AeroSimVR\Audio\Radio"; os.makedirs(O,exist_ok=True); g=np.random.default_rng(3); R=16000; tot=0
who={l[0]:l[3] for l in json.load(open(D+r"\radio_lines.json"))}
for f in glob.glob(D+r"\raw\*.wav"):
    w=wave.open(f); r=w.getframerate(); x=np.frombuffer(w.readframes(w.getnframes()),"<i2").astype(float)/32768; name=os.path.basename(f)[:-4]
    if w.getnchannels()==2: x=x[::2]
    p={"B":.93}.get(who[name],1.); x=np.interp(np.arange(0,len(x),r*p/R),np.arange(len(x)),x)
    a=np.nonzero(np.abs(x)>.01)[0]; x=x[max(a[0]-400,0):a[-1]+800]; x=np.r_[np.zeros(1100),x,np.zeros(1500)]
    fr=np.fft.rfftfreq(len(x),1/R); X=np.fft.rfft(x)/(1+(380/np.maximum(fr,1))**6)/(1+(fr/2900)**8); x=np.fft.irfft(X,len(x)); x/=np.abs(x).max()
    x=np.tanh(3.2*x)*.75+.018*g.standard_normal(len(x)); k=np.exp(-np.arange(900)/220)*g.standard_normal(900)*.22; x[:900]+=k; x[-900:]+=k*np.linspace(1,0,900)
    x=x/np.abs(x).max()*.85; o=wave.open(O+"\\"+name+".wav","wb"); o.setnchannels(1); o.setsampwidth(2); o.setframerate(R); o.writeframes((x*32767).astype("<i2").tobytes()); tot+=len(x)/R; o.close()
print(len(who),"lines",round(tot),"s")
