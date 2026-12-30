import math,copy,json,logging,logging.handlers,os,queue,struct,subprocess,threading,time
from pathlib import Path
from control import DEFAULT,validate,desired,parse_report,smooth_target,continuous_payload,QuietStop,ThermalPolicy
from usb_device import Device
from paths import ROOT,SENSORS
from screen_service import ScreenService
class Controller(threading.Thread):
 def __init__(self):
  super().__init__(daemon=True);self.lock=threading.Lock();self.stop_event=threading.Event();self.cfg=copy.deepcopy(DEFAULT);self.revision=0;self.dev=None;self.original=None;self.sensor=None;self.last_state_write=0;self.sensor_time=0;self.cpu=self.gpu=None;self.control_temp=None;self.hot_protection=False;self.recovered=False;self.status={'connected':False,'message':'正在连接 USB…','rpm':None,'target':None,'cpu':None,'gpu':None,'firmware':'—'};self.light_request=False
  try:
   candidate=copy.deepcopy(DEFAULT);candidate.update(json.loads((ROOT/'settings.json').read_text(encoding='utf8')));validate(candidate);self.cfg=candidate
  except Exception:pass
  handler=logging.handlers.RotatingFileHandler(ROOT/'app.log',maxBytes=1000000,backupCount=3,encoding='utf8');logging.basicConfig(level=logging.INFO,handlers=[handler],format='%(asctime)s %(message)s')
  self.screen=ScreenService(self)
 def configure(self,cfg,light=False):
  validate(cfg)
  with self.lock:self.cfg=copy.deepcopy(cfg);self.revision+=1;self.light_request|=light
  tmp=ROOT/'settings.tmp';tmp.write_text(json.dumps(cfg,ensure_ascii=False,indent=2),encoding='utf8');tmp.replace(ROOT/'settings.json')
 def snapshot(self):
  with self.lock:return dict(self.status)
 def update(self,**kw):
  with self.lock:self.status.update(kw);snapshot=dict(self.status)
  if time.monotonic()-self.last_state_write>2:
   try:
    tmp=ROOT/'runtime-status.tmp';tmp.write_text(json.dumps(snapshot,ensure_ascii=False,indent=2),encoding='utf8');tmp.replace(ROOT/'runtime-status.json');self.last_state_write=time.monotonic()
   except OSError:pass
 def sensors(self):
  while not self.stop_event.is_set():
   try:
    self.sensor=subprocess.Popen([str(SENSORS/'TemperatureReaderV3.exe'),str(os.getpid())],cwd=SENSORS,stdout=subprocess.PIPE,stderr=subprocess.DEVNULL,text=True,creationflags=0x08000000)
    thermal=ThermalPolicy()
    for line in self.sensor.stdout:
     data=json.loads(line);stamp=time.monotonic();raw_cpu=data.get('cpu');raw_gpu=data.get('gpu')
     valid=all(isinstance(v,(int,float)) and math.isfinite(v) and 0<v<=120 for v in (raw_cpu,raw_gpu))
     if valid:filtered,protection,recovered=thermal.update(stamp,stamp,raw_cpu,raw_gpu)
     else:thermal=ThermalPolicy();filtered=None;protection=False;recovered=False
     with self.lock:
      self.cpu=thermal.cpu;self.gpu=thermal.gpu;self.sensor_time=stamp;self.control_temp=filtered;self.hot_protection=protection;self.recovered=recovered
      self.status.update(cpu=self.cpu,gpu=self.gpu,raw_cpu=raw_cpu,raw_gpu=raw_gpu,temperature_samples=len(thermal.cpu_samples),sample_interval_s=round(stamp-self.last_sample,3) if hasattr(self,'last_sample') else None)
      self.last_sample=stamp
     if self.stop_event.is_set():break
   except Exception:logging.exception('Sensor reader')
   if self.stop_event.wait(3):break
 def receive(self,timeout=200):
  data=parse_report(self.dev.io(timeout=timeout))
  if data:
   self.last_device_response=time.monotonic()
   cmd,p=data
   if cmd==0xc6:self.screen.acks.append(p)
   if cmd==6 and len(p)==3:
    self.last_heartbeat=time.monotonic();self.update(rpm=int.from_bytes(p[:2],'little'))
   return cmd,p
 def query(self,cmd,payload=b'',ack=False):
  for attempt in range(2):
   self.dev.send(cmd,payload);end=time.monotonic()+1.5
   while time.monotonic()<end:
    p=self.receive()
    if p and p[0]==cmd:
     if ack and p[1]!=b'\0':raise RuntimeError('设备拒绝命令 '+hex(cmd))
     return p[1]
  raise TimeoutError('设备未确认命令 '+hex(cmd))
 def connect(self):
  self.dev=Device();self.last_heartbeat=self.last_device_response=time.monotonic();version=self.query(1).decode('ascii',errors='replace')
  if version!='3.0.3':raise RuntimeError('尚未验证此固件版本：'+version)
  original={'cooling':self.query(0x25).hex(),'light':self.query(0x13).hex(),'light_on':self.query(0x11).hex()}
  if len(bytes.fromhex(original['cooling'])) not in (5,15) or len(bytes.fromhex(original['light']))!=8:raise RuntimeError('设备配置格式不匹配')
  backup=ROOT/'device_backup.json'
  if not backup.exists():backup.write_text(json.dumps(original,indent=2),encoding='utf8')
  self.screen.connected();self.original=self.original or original;self.query(0x20,b'\x01',True);self.update(connected=True,firmware=version,message='USB 已连接 · BRB02');logging.info('Connected firmware %s',version)
 def restore(self):
  if self.dev and self.original:
   try:self.screen.restore()
   except Exception:logging.exception('Restore screen switch')
   try:
    self.query(0x20,b'\x01',True)
    self.query(0x24,bytes.fromhex(self.original['cooling']),True)
    self.query(0x12,bytes.fromhex(self.original['light']),True)
    self.query(0x10,bytes.fromhex(self.original['light_on']),True)
   except Exception:logging.exception('Restore settings')
 def check_heartbeat(self):
  now=time.monotonic()
  # Firmware can pause RPM notifications during image transfer. Only actual USB
  # replies count as liveness; do not fabricate RPM measurements from image ACKs.
  transferring=self.screen.upload is not None or now<self.screen.heartbeat_grace_until
  last=self.last_device_response if transferring else self.last_heartbeat
  if now-last>5:raise TimeoutError('USB 通信超时' if transferring else '转速心跳超时')
 def may_adjust_cooling(self,emergency,sent):
  if self.screen.upload is None:return True
  if emergency and sent!=4800:
   self.screen.interrupt('优先执行高温或传感器保护，请稍后重新上传')
   return True
  return False
 def run(self):
  threading.Thread(target=self.sensors,daemon=True).start();sent=None;last_send=0;last_drop=0;applied_revision=-1;startup=True;smoothed=None;last_tick=time.monotonic();filtered=None;quiet_gate=QuietStop();fan_stopped=False
  while not self.stop_event.is_set():
   try:
    if self.dev is None:self.connect();sent=None;last_send=0;applied_revision=-1;startup=True;smoothed=self.snapshot().get('rpm');last_tick=time.monotonic();filtered=None;quiet_gate=QuietStop();fan_stopped=False
    with self.lock:cfg=copy.deepcopy(self.cfg);rev=self.revision;cpu=self.cpu;gpu=self.gpu;filtered=self.control_temp;hot_protection=self.hot_protection;recovered=self.recovered;age=time.monotonic()-self.sensor_time;light=self.light_request
    now=time.monotonic();dt=min(now-last_tick,2);last_tick=now
    fallback=age>8 or any(v is None or not isinstance(v,(int,float)) or not 0<v<=120 for v in (cpu,gpu))
    emergency=cfg['mode']=='auto' and (fallback or hot_protection)
    target=desired(cfg,filtered,filtered,age) if cfg['mode']=='auto' and not fallback else desired(cfg,cpu,gpu,age)
    if (light or (startup and cfg.get('light_dirty'))) and self.screen.upload is None:
     effects=bytearray.fromhex(self.original['light']);effects[-3:]=bytes.fromhex(cfg['color'][1:]);self.query(0x12,effects,True);self.query(0x10,bytes([int(cfg['light_on'])]),True)
     with self.lock:
      if self.revision==rev:self.light_request=False
    startup=False
    hottest=max(cpu,gpu) if not fallback else 120
    want_stop=quiet_gate.update(now,hottest,cfg['mode']=='auto' and cfg.get('stop_below_40',True),emergency or fallback)
    # Normal short commands interrupt the MCU's image stream. Delay routine
    # changes until completion; temperature sampling and emergency control stay live.
    if self.screen.upload is not None and want_stop and not fan_stopped:want_stop=False
    if want_stop:
     if not fan_stopped:self.query(0x20,b'\x00',True);fan_stopped=True
     self.update(cpu=cpu,gpu=gpu,target=0,message='低温静音 · 风扇停转（42°C 恢复）');self.screen.tick();self.receive(0 if self.screen.upload is not None else 200)
     self.check_heartbeat()
     continue
    if fan_stopped:
     self.screen.interrupt('温控需要恢复风扇运行，请稍后重新上传')
     self.query(0x20,b'\x01',True);fan_stopped=False;sent=None;smoothed=600
    if emergency:target=4800
    smoothed=smooth_target(smoothed,target,dt,emergency,recovered);target=int(round(smoothed/10)*10)
    if (sent is None or (emergency and sent!=4800) or (now-last_send>=5 and abs(sent-target)>=150)) and self.may_adjust_cooling(emergency,sent):
     self.query(0x24,continuous_payload(target),True);sent=target;last_send=now;logging.info("Cooling command target=%d RPM",target)
    fallback=cfg['mode']=='auto' and (age>8 or cpu is None or gpu is None)
    message='温度缺失或过期 · 保护转速 4800 RPM' if fallback else ('连续温控 · 温度滤波与转速平滑' if cfg['mode']=='auto' else '手动调速')
    if cfg['mode']=='auto' and hot_protection:message='持续高温 / 极高温保护 · 全速散热'
    elif cfg['mode']=='auto' and not fallback:message=f'连续温控 · 控制温度 {filtered:.1f}°C'
    self.update(cpu=cpu if age<=8 else None,gpu=gpu if age<=8 else None,target=sent,message=message,control_temp=round(filtered,1) if not fallback else None,protection=emergency)
    self.screen.tick();self.receive(0 if self.screen.upload is not None else 200)
    self.check_heartbeat()
   except Exception as exc:
    logging.exception('USB reconnect');self.update(connected=False,rpm=None,target=None,message=str(exc)+' · 正在重连')
    if self.dev:
     try:self.dev.close()
     except Exception:pass
    self.dev=None
    if self.stop_event.wait(2):break
  self.restore()
  if self.dev:self.dev.close()
  if self.sensor:
   try:self.sensor.terminate()
   except Exception:pass
  self.last_state_write=0;self.update(connected=False,rpm=None,target=None,cpu=None,gpu=None,screen_busy=False,message='后台温控已退出，已尝试恢复设备配置',screen_message='后台温控已退出')
 def stop(self):self.stop_event.set()
