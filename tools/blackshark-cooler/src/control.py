import json,math,time
DEFAULT={'mode':'auto','manual_rpm':3500,'curve':[[30,600],[40,600],[50,1000],[60,1800],[70,2800],[80,3800],[90,4800],[100,4800]],'stop_below_40':True,'light_on':True,'color':'#0048ff','light_dirty':False}
def validate(cfg):
 if cfg['mode'] not in ('auto','manual'):raise ValueError('无效控制模式')
 if not 600<=int(cfg['manual_rpm'])<=4800:raise ValueError('转速范围是 600–4800 RPM')
 curve=cfg['curve']
 if not 4<=len(curve)<=16:raise ValueError('曲线需要 4–16 个点')
 for i,(t,r) in enumerate(curve):
  if not 20<=t<=105 or not 600<=r<=4800:raise ValueError('温度范围 20–105°C，转速范围 600–4800 RPM')
  if i and (t<=curve[i-1][0] or r<curve[i-1][1]):raise ValueError('温度必须递增，转速不能递减')
 if len(cfg['color'])!=7 or cfg['color'][0]!='#':raise ValueError('无效颜色')
 int(cfg['color'][1:],16)
 return cfg
def desired(cfg,cpu,gpu,age):
 if cfg['mode']=='manual':return int(cfg['manual_rpm'])
 if age>8 or any(t is None or not math.isfinite(t) or not 0<t<=120 for t in (cpu,gpu)):return 4800
 t=max(cpu,gpu);curve=cfg['curve']
 if t>=90:return 4800
 if t<=curve[0][0]:return curve[0][1]
 for (a,x),(b,y) in zip(curve,curve[1:]):
  if t<=b:return round(x+(y-x)*(t-a)/(b-a))
 return curve[-1][1]

def smooth_target(previous,target,dt,emergency=False,recovered=False):
 if previous is None or emergency:return float(target)
 delta=target-previous
 if abs(delta)<100:return previous
 return previous+min(delta,80*dt) if delta>0 else previous+max(delta,-(140 if recovered else 60)*dt)

def continuous_payload(rpm):
 import struct
 if not 600<=rpm<=4800:raise ValueError('RPM 超出范围')
 return bytes([0,1,1])+b''.join(struct.pack('<BH',t,int(rpm)) for t in (20,45,70,100))

def parse_report(raw):
 if len(raw)<5 or raw[0]!=0 or raw[1]!=0xa5:return None
 n=raw[2]
 if not 4<=n<=64 or len(raw)<n+1:return None
 p=raw[1:1+n]
 # Firmware 3.0.3 returns stale checksum bytes for several configuration reads.
 # Heartbeat frames use the documented additive checksum; reject corrupt telemetry.
 if p[2]==6 and (sum(p[:-1])&255)!=p[-1]:return None
 return p[2],p[3:-1]

GEARS=(1500,2500,3500,4800)
GEAR_NAMES=('安静','均衡','强劲','极速')

class QuietStop:
 def __init__(self):self.since=None;self.stopped=False
 def update(self,now,temp,enabled,emergency):
  if not enabled or emergency or temp is None:self.since=None;self.stopped=False;return False
  if temp<40:
   if self.since is None:self.since=now
  else:self.since=None
  self.stopped=(self.stopped and temp<42) or (self.since is not None and now-self.since>=20)
  return self.stopped

class ThermalPolicy:
 """Process each fresh sensor sample once; do not turn one spike into sustained heat."""
 def __init__(self):
  self.cpu_samples=[];self.gpu_samples=[];self.cpu=None;self.gpu=None;self.last_id=None;self.last_time=None;self.filtered=None;self.hot_since=None;self.cool_since=None;self.emergency=False;self.recovered=False
 def update(self,now,sample_id,cpu,gpu):
  if sample_id==self.last_id:return self.filtered,self.emergency,self.recovered
  self.last_id=sample_id;raw=max(cpu,gpu)
  self.cpu_samples=(self.cpu_samples+[cpu])[-6:];self.gpu_samples=(self.gpu_samples+[gpu])[-6:]
  def average(values):return (sum(values)-max(values))/(len(values)-1) if len(values)>1 else values[0]
  self.cpu=average(self.cpu_samples);self.gpu=average(self.gpu_samples);measured=max(self.cpu,self.gpu)
  dt=0 if self.last_time is None else min(now-self.last_time,8);self.last_time=now
  if self.filtered is None:self.filtered=measured
  else:self.filtered+=(measured-self.filtered)*(1-math.exp(-dt/(6 if measured>self.filtered else 3)))
  if raw>=90:
   if self.hot_since is None:self.hot_since=now
  else:self.hot_since=None
  if raw<85:
   if self.cool_since is None:self.cool_since=now
  else:self.cool_since=None
  self.emergency=raw>=98 or (self.hot_since is not None and now-self.hot_since>=4)
  self.recovered=self.cool_since is not None and now-self.cool_since>=6
  return self.filtered,self.emergency,self.recovered
