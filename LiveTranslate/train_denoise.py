"""Train a small spectral mask for 16 kHz mono audio. Requires NumPy and SciPy."""
from pathlib import Path
import numpy as np
from scipy.io import wavfile
from scipy.signal import lfilter

rng = np.random.default_rng(217)
freq = np.arange(257)
edges = np.round(np.linspace(0, 16, 33)**2).astype(int)
edges = np.maximum(edges, np.arange(33))
bands = np.searchsorted(edges[1:], freq, side="right").clip(0,31)
window = np.sin(np.pi * np.arange(512) / 512)
def spectral(samples):
    frames = np.lib.stride_tricks.sliding_window_view(samples,512)[::256]
    power = abs(np.fft.rfft(frames*window))**2
    return np.array([power[:,bands==i].mean(1) for i in range(32)]).T

def features(power):
    log = np.log(power+1e-9)
    centered = log-log.mean(1,keepdims=True)
    previous = np.vstack([centered[:1],centered[:-1]])
    return np.hstack([centered,centered-previous]).clip(-10,10)/5

def training_data():
    recordings = [wavfile.read(p)[1] for p in sorted(Path('train-audio').glob('*.wav'))]
    for i in range(900):
        source = recordings[i%len(recordings)]
        offset = rng.integers(0,len(source)-32000)
        clean = source[offset:offset+32000].astype(float)
        clean /= np.std(clean)+1e-8
        if i%2:
            delay = rng.integers(180,1200)
            clean[delay:] += rng.uniform(.08,.35)*clean[:-delay]
        noise = rng.normal(size=len(clean))
        noise = lfilter([1],[1,-rng.uniform(-.4,.985)],noise)
        if i%3==0:
            noise += rng.uniform(.1,2)*np.sin(np.arange(len(clean))*rng.uniform(.01,.2))
        noise *= rng.uniform(.3,1.6)/(noise.std()+1e-8)
        if i%5==0: noise *= .04
        signal = spectral(clean)
        mixture = spectral(clean+noise)
        target = np.sqrt(signal/(signal+spectral(noise)+1e-8))
        yield features(mixture),target

def train():
    pairs=list(training_data())
    x,y = [np.vstack(a).astype('f') for a in zip(*pairs)]
    w = rng.normal(0,.12,(64,64)).astype('f')
    b = np.zeros(64,'f')
    v = rng.normal(0,.12,(64,32)).astype('f')
    c = np.zeros(32,'f')
    params=[w,b,v,c]
    moments=[np.zeros_like(p) for p in params]
    squares=[np.zeros_like(p) for p in params]
    for step in range(1,2401):
        indices=rng.integers(0,len(x),384)
        batch=x[indices]
        hidden=np.maximum(0,batch@w+b)
        output=1/(1+np.exp(-(hidden@v+c).clip(-20,20)))
        delta=(output-y[indices])*output*(1-output)/len(batch)
        back=(delta@v.T)*(hidden>0)
        grads=[batch.T@back,back.sum(0),hidden.T@delta,delta.sum(0)]
        for p,g,m,s in zip(params,grads,moments,squares):
            m[:]=.9*m+.1*g
            s[:]=.999*s+.001*g*g
            p-=.002*m/(np.sqrt(s)+1e-7)
        if step%600==0: print(step,np.mean((output-y[indices])**2),flush=True)
    with open('denoise.bin','wb') as out:
        for p in params:out.write(p.astype('>f4').tobytes())

if __name__=='__main__':train()
