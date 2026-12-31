import copy,ctypes,json,os,sys,subprocess
from pathlib import Path
from PySide6.QtCore import Qt,QTimer,QPointF,QRectF,Signal
from PySide6.QtGui import QColor,QPainter,QPen,QFont,QFontDatabase,QIcon,QPixmap,QAction,QPainterPath
from PySide6.QtWidgets import QScrollArea,QApplication,QMainWindow,QWidget,QVBoxLayout,QHBoxLayout,QLabel,QPushButton,QGroupBox,QComboBox,QSpinBox,QTableWidget,QTableWidgetItem,QHeaderView,QTabWidget,QColorDialog,QCheckBox,QSystemTrayIcon,QMenu,QMessageBox,QSlider,QToolButton,QStyle,QSizeGrip
from controller import Controller,ROOT
from control import validate,GEARS,GEAR_NAMES
import startup,math,logging
import update_owner
from paths import ASSETS,ENTRY
from screen_ui import ScreenPanel
from conflicts import vendor_processes,stop_vendor_processes,restore_vendor_processes
def window_preferences():
 try:return json.loads((ROOT/'window.json').read_text(encoding='utf8'))
 except (OSError,ValueError):return {}
def save_window_preferences(**changes):
 prefs=window_preferences();prefs.update(changes);temp=ROOT/'window.tmp';temp.write_text(json.dumps(prefs,ensure_ascii=False),encoding='utf8');temp.replace(ROOT/'window.json')
class TitleBar(QWidget):
 def __init__(self,window,owner):
  super().__init__();self.window=window;self.setFixedHeight(34);row=QHBoxLayout(self);row.setContentsMargins(10,0,0,0);row.setSpacing(0)
  logo=QLabel();logo.setPixmap(owner.windowIcon().pixmap(18,18));row.addWidget(logo);title=QLabel(window.windowTitle());title.setStyleSheet('font-size:12px;padding-left:7px;color:#9aacc4');row.addWidget(title,1)
  self.pin=QToolButton();self.pin.setCheckable(True);self.pin.setChecked(owner.pinned);self.pin.setToolTip('置顶 / 取消置顶');self.pin.setFixedSize(36,32)
  pix=QPixmap(24,24);pix.fill(Qt.transparent);p=QPainter(pix);p.setRenderHint(QPainter.Antialiasing);p.setPen(QPen(QColor('#85c9ff'),1.8));p.drawLine(8,4,16,4);p.drawLine(9,4,9,10);p.drawLine(15,4,15,10);p.drawLine(9,10,6,14);p.drawLine(15,10,18,14);p.drawLine(6,14,18,14);p.drawLine(12,14,12,21);p.end();self.pin.setIcon(QIcon(pix));self.pin.setStyleSheet('QToolButton{border:0;background:transparent} QToolButton:hover{background:#1b304b} QToolButton:checked{background:#245f9b}');self.pin.toggled.connect(owner.set_pinned);row.addWidget(self.pin)
  for standard,tip,callback in [(QStyle.SP_TitleBarMinButton,'最小化',window.showMinimized),(QStyle.SP_TitleBarMaxButton,'最大化 / 还原',self.toggle_max),(QStyle.SP_TitleBarCloseButton,'关闭到托盘',window.close)]:
   button=QToolButton();icon=window.style().standardIcon(standard).pixmap(18,18);ip=QPainter(icon);ip.setCompositionMode(QPainter.CompositionMode_SourceIn);ip.fillRect(icon.rect(),QColor('#bed2eb'));ip.end();button.setIcon(QIcon(icon));button.setToolTip(tip);button.setFixedSize(36,32);button.setStyleSheet('QToolButton{border:0;background:transparent} QToolButton:hover{background:'+('#ad3348' if standard==QStyle.SP_TitleBarCloseButton else '#1b304b')+'}');button.clicked.connect(callback);row.addWidget(button)
 def toggle_max(self):self.window.showNormal() if self.window.isMaximized() else self.window.showMaximized()
 def mousePressEvent(self,event):
  if event.button()==Qt.LeftButton and self.window.windowHandle():self.window.windowHandle().startSystemMove()
 def mouseDoubleClickEvent(self,event):
  if event.button()==Qt.LeftButton:self.toggle_max()

def border_hit(window,eventType,message):
 if sys.platform!='win32' or window.isMaximized():return None
 from ctypes import wintypes
 msg=wintypes.MSG.from_address(int(message))
 if msg.message!=0x84:return None
 rect=wintypes.RECT();get_rect=ctypes.windll.user32.GetWindowRect;get_rect.argtypes=[wintypes.HWND,ctypes.POINTER(wintypes.RECT)];get_rect(int(window.winId()),ctypes.byref(rect));x=ctypes.c_short(msg.lParam&65535).value;y=ctypes.c_short((msg.lParam>>16)&65535).value
 left=x<rect.left+7;right=x>=rect.right-7;top=y<rect.top+7;bottom=y>=rect.bottom-7
 if top and left:return 13
 if top and right:return 14
 if bottom and left:return 16
 if bottom and right:return 17
 if left:return 10
 if right:return 11
 if top:return 12
 if bottom:return 15
 return None
class Curve(QWidget):
 pointsChanged=Signal(list)
 def __init__(self,cfg):super().__init__();self.points=copy.deepcopy(cfg['curve']);self.temp=None;self.rpm=None;self.setMinimumHeight(210);self.drag_index=None;self.axes=(20,105,0,4800);self.setMouseTracking(True);self.setToolTip('拖动蓝色控制点修改曲线；双击空白处添加点，右键控制点删除。修改后请保存应用。')
 def paintEvent(self,event):
  p=QPainter(self);p.setRenderHint(QPainter.Antialiasing);w=self.width();h=self.height();left=48;bottom=h-25
  valid=self.temp is not None and self.rpm is not None and math.isfinite(self.temp) and math.isfinite(self.rpm)
  low=0
  high=max(4800,math.ceil((self.rpm+150)/500)*500) if valid and self.rpm>4800 else 4800
  xmin=min(20,self.temp-2) if valid else 20;xmax=max(105,self.temp+2) if valid else 105
  self.axes=(xmin,xmax,low,high)
  def xy(t,r):return QPointF(left+(t-xmin)/(xmax-xmin)*(w-left-20),bottom-(r-low)/(high-low)*(h-45))
  p.setFont(QFont('Segoe UI',9))
  for r in [low,round((low+high)/2),high]:
   a=xy(xmin,r);p.setPen(QColor('#263244'));p.drawLine(a,xy(xmax,r));p.setPen(QColor('#94a3b8'));p.drawText(0,int(a.y())+4,str(r))
  for t in [20,40,60,80,100]:p.drawText(int(xy(t,low).x())-10,h-4,str(t)+'°')
  p.setPen(QPen(QColor('#409eff'),3));pts=[xy(*v) for v in self.points]
  for a,b in zip(pts,pts[1:]):p.drawLine(a,b)
  for a in pts:p.setBrush(QColor('#409eff'));p.drawEllipse(a,4,4)
  if valid:
   point=xy(self.temp,self.rpm);p.setPen(QPen(QColor('#63c5ff'),1,Qt.DashLine));p.drawLine(QPointF(point.x(),20),QPointF(point.x(),bottom));p.drawLine(QPointF(left,point.y()),QPointF(w-20,point.y()))
   p.setPen(QPen(QColor('#f0f8ff'),2));p.setBrush(QColor('#39bbff'));p.drawEllipse(point,6,6)
   p.setFont(QFont('Microsoft YaHei',9));text=f'实测  {self.temp:.1f}°C  ·  {self.rpm:.0f} RPM';tw=p.fontMetrics().horizontalAdvance(text)+20
   x=max(left+4,min(point.x()+12,w-tw-12));y=point.y()-36
   if y<12:y=point.y()+12
   y=min(y,bottom-30);box=QRectF(x,y,tw,28);p.setPen(QPen(QColor('#3776b4'),1));p.setBrush(QColor('#12243a'));p.drawRoundedRect(box,5,5);p.setPen(QColor('#eaf6ff'));p.drawText(box,Qt.AlignCenter,text)
  else:
   p.setPen(QColor('#94a3b8'));p.drawText(QRectF(left,0,w-left-20,20),Qt.AlignRight,'等待实时温度和转速…')
 def point_at(self,pos):
  xmin,xmax,low,high=self.axes;w=self.width();h=self.height()
  for i,(t,r) in enumerate(self.points):
   x=48+(t-xmin)/(xmax-xmin)*(w-68);y=h-25-(r-low)/(high-low)*(h-45)
   if (pos.x()-x)**2+(pos.y()-y)**2<14**2:return i
 def from_position(self,pos):
  xmin,xmax,low,high=self.axes
  return round(xmin+(pos.x()-48)/(self.width()-68)*(xmax-xmin)),round((low+(self.height()-25-pos.y())/(self.height()-45)*(high-low))/50)*50
 def mousePressEvent(self,event):
  i=self.point_at(event.position())
  if event.button()==Qt.RightButton and i is not None and len(self.points)>4:
   self.points.pop(i);self.pointsChanged.emit(copy.deepcopy(self.points));self.update();return
  if event.button()==Qt.LeftButton:self.drag_index=i
 def mouseMoveEvent(self,event):
  if self.drag_index is None:
   self.setCursor(Qt.OpenHandCursor if self.point_at(event.position()) is not None else Qt.ArrowCursor);return
  i=self.drag_index;t,r=self.from_position(event.position());a=self.points[i-1] if i else [19,600];b=self.points[i+1] if i<len(self.points)-1 else [106,4800]
  self.points[i]=[max(a[0]+1,min(b[0]-1,t)),max(a[1],min(b[1],r))];self.pointsChanged.emit(copy.deepcopy(self.points));self.update()
 def mouseReleaseEvent(self,event):self.drag_index=None;self.setCursor(Qt.ArrowCursor)
 def mouseDoubleClickEvent(self,event):
  if len(self.points)>=16:return
  t,r=self.from_position(event.position());t=max(20,min(105,t))
  if any(abs(t-p[0])<1 for p in self.points):return
  before=[p for p in self.points if p[0]<t];after=[p for p in self.points if p[0]>t];r=max(before[-1][1] if before else 600,min(after[0][1] if after else 4800,r));self.points.append([t,r]);self.points.sort();self.pointsChanged.emit(copy.deepcopy(self.points));self.update()
class MiniCurve(QWidget):
 def __init__(self,owner):
  super().__init__();self.setWindowFlag(Qt.FramelessWindowHint,True);self.setWindowFlag(Qt.WindowStaysOnTopHint,owner.pinned);self.owner=owner;self.setWindowTitle('黑鲨 · 迷你曲线');self.setWindowIcon(owner.windowIcon());self.resize(560,325);self.setMinimumSize(420,280)
  outer=QVBoxLayout(self);outer.setContentsMargins(1,1,1,1);outer.setSpacing(0);self.titlebar=TitleBar(self,owner);self.pin=self.titlebar.pin;outer.addWidget(self.titlebar);content=QWidget();outer.addWidget(content,1);layout=QVBoxLayout(content);layout.setContentsMargins(12,4,12,8);layout.setSpacing(5);row=QHBoxLayout();self.info=QLabel('实时温控');row.addWidget(self.info,1)
  save=QPushButton('保存');save.setStyleSheet('padding:4px 10px');save.clicked.connect(owner.apply_cooling);row.addWidget(save)
  full=QPushButton('完整界面');full.setStyleSheet('padding:4px 10px');full.clicked.connect(self.show_full);row.addWidget(full);layout.addLayout(row)
  self.curve=Curve(owner.cfg);self.curve.points=copy.deepcopy(owner.graph.points);self.curve.pointsChanged.connect(owner.mini_curve_changed);layout.addWidget(self.curve,1)
  self.setToolTip('拖动调节点后点击保存；双击添加点，右键删除点。')
 def show_full(self):self.owner.show_full()
 def nativeEvent(self,eventType,message):
  hit=border_hit(self,eventType,message)
  return (True,hit) if hit is not None else super().nativeEvent(eventType,message)
 def closeEvent(self,event):event.ignore();self.hide()
class Window(QMainWindow):
 def __init__(self,preview=False):
  super().__init__();self.pinned=bool(window_preferences().get('pinned',True));self.setWindowFlag(Qt.FramelessWindowHint,True);self.setWindowFlag(Qt.WindowStaysOnTopHint,self.pinned);self.preview=preview;self.ctrl=Controller();self.cfg=copy.deepcopy(self.ctrl.cfg)
  if len(self.cfg['curve'])==4:
   old=self.cfg['curve'];expanded=[]
   for a,b in zip(old,old[1:]):expanded.extend([a,[round((a[0]+b[0])/2),round((a[1]+b[1])/2)]])
   expanded.append(old[-1]);expanded.insert(0,[max(20,old[0][0]-10),old[0][1]]) if old[0][0]>20 else None;self.cfg['curve']=expanded
  self.setWindowTitle('黑鲨散热控制');self.resize(820,900);self.setMinimumSize(740,660)
  root=QWidget();root.setMinimumHeight(855);scroll=QScrollArea();scroll.setWidgetResizable(True);scroll.setWidget(root);self.setCentralWidget(scroll);v=QVBoxLayout(root);v.setContentsMargins(20,20,20,18);v.setSpacing(16)
  top=QHBoxLayout();brand=QLabel('BLACK SHARK  /  散热控制');brand.setStyleSheet('font-size:22px;font-weight:700;color:#edf4ff');top.addWidget(brand);top.addStretch();self.device=QLabel('USB · 正在连接');top.addWidget(self.device);mini_button=QPushButton('迷你曲线');mini_button.setStyleSheet('padding:6px 10px');mini_button.clicked.connect(self.show_mini);top.addWidget(mini_button);v.addLayout(top)
  sub=QLabel('自动温控、实时转速与灯光，在一个窗口里。');sub.setStyleSheet('color:#94a3b8');v.addWidget(sub)
  metrics=QHBoxLayout();self.metrics=[]
  for name,unit in [('当前风扇转速','RPM'),('CPU 温度','°C'),('GPU 温度','°C')]:
   box=QGroupBox(name);bv=QVBoxLayout(box);value=QLabel('—');value.setStyleSheet('font-size:34px;font-weight:600;color:#409eff');bv.addWidget(value);bv.addWidget(QLabel(unit));metrics.addWidget(box);self.metrics.append(value)
  v.addLayout(metrics);tabs=QTabWidget();self.tabs=tabs;v.addWidget(tabs,1)
  cooling=QWidget();cv=QVBoxLayout(cooling);cv.setContentsMargins(18,18,18,12);tabs.addTab(cooling,'风扇与温控')
  row=QHBoxLayout();row.addWidget(QLabel('控制模式'));self.mode=QComboBox();self.mode.addItems(['自动 · CPU / GPU 联动','手动 · 固定转速']);self.mode.setCurrentIndex(0 if self.cfg['mode']=='auto' else 1);row.addWidget(self.mode);row.addStretch();row.addWidget(QLabel('手动目标'));self.manual=QSpinBox();self.manual.setRange(600,4800);self.manual.setSingleStep(50);self.manual.setSuffix(' RPM');self.manual.setButtonSymbols(QSpinBox.NoButtons);self.manual.setValue(self.cfg['manual_rpm']);row.addWidget(self.manual);cv.addLayout(row)
  self.graph=Curve(self.cfg);cv.addWidget(self.graph)
  self.table=QTableWidget(0,2);self.table.setHorizontalHeaderLabels(['CPU / GPU 较高温度 (°C)','目标转速 (RPM)']);self.table.horizontalHeader().setSectionResizeMode(QHeaderView.Stretch);self.table.verticalHeader().hide();self.table.verticalHeader().setDefaultSectionSize(44);self.table.horizontalHeader().setFixedHeight(36);self.table.setMinimumHeight(216);self.table.setMaximumHeight(392);self.table.setVerticalScrollBarPolicy(Qt.ScrollBarAsNeeded);self.table.setStyleSheet("QSpinBox{padding:3px 10px;border-radius:0;min-height:30px;}")
  self.graph.pointsChanged.connect(self.curve_changed);self.populate_curve(self.cfg['curve'])
  cv.addWidget(self.table)
  self.stop_low=QCheckBox('低于 40°C 稳定 20 秒后停转，达到 42°C 自动恢复');self.stop_low.setChecked(self.cfg.get('stop_below_40',True));cv.addWidget(self.stop_low)
  hint=QLabel('拖动控制点调整曲线；双击添加，右键删除（4–16 点）。每 0.5 秒采样，最近 6 次去掉一个最大值后取平均；持续 90°C 约 4 秒或达到 98°C 全速；回落后加快降速。');hint.setWordWrap(True);cv.addWidget(hint)
  button=QPushButton('保存并应用温控设置');button.clicked.connect(self.apply_cooling);cv.addWidget(button)
  light=QWidget();lv=QVBoxLayout(light);lv.setContentsMargins(24,24,24,24);tabs.addTab(light,'灯光')
  title=QLabel('让灯光保持你喜欢的颜色');title.setStyleSheet('font-size:20px;font-weight:600');lv.addWidget(title);self.light_on=QCheckBox('开启散热器灯光');self.light_on.setChecked(self.cfg['light_on']);lv.addWidget(self.light_on);self.color=QPushButton(self.cfg['color'].upper());self.color.setMinimumHeight(80);self.color.clicked.connect(self.pick_color);lv.addWidget(self.color);self.refresh_color();lv.addWidget(QLabel('保留设备当前灯效，单独调整 RGB 颜色和灯光开关。'));lb=QPushButton('保存并应用灯光');lb.clicked.connect(self.apply_light);lv.addWidget(lb);lv.addStretch()
  self.screen_panel=ScreenPanel(self.ctrl,preview);tabs.addTab(self.screen_panel,'小屏幕')
  about=QWidget();av=QVBoxLayout(about);av.setContentsMargins(24,24,24,24);tabs.addTab(about,'运行状态')
  self.autostart=QCheckBox("登录 Windows 后自动在托盘运行");self.autostart.setChecked(False if preview else self.read_startup_state());self.autostart.toggled.connect(self.change_startup);av.addWidget(self.autostart);self.details=QLabel();self.details.setWordWrap(True);av.addWidget(self.details);info=QLabel('• 熄屏、锁屏、最小化后，后台温控继续运行。\n• USB 读写有超时；掉线后自动重连并重新应用设置。\n• 自动模式下，任一温度缺失或超过 8 秒未更新，使用 4800 RPM。\n• 点击窗口关闭按钮将收起到托盘；彻底退出会尝试恢复启动前配置。\n• 电脑睡眠期间无法继续采集温度；唤醒后自动重连。\n• 请退出原版装备箱，避免两个程序同时调速。');info.setWordWrap(True);av.addWidget(info);av.addStretch();openlog=QPushButton('打开日志所在文件夹');openlog.clicked.connect(lambda:os.startfile(str(ROOT)));av.addWidget(openlog)
  self.message=QLabel('正在初始化后台控制…');self.message.setWordWrap(True);v.addWidget(self.message)
  self.setWindowIcon(QIcon(str(ASSETS/'app.ico')))
  self.titlebar=TitleBar(self,self);self.pin=self.titlebar.pin;self.setMenuWidget(self.titlebar)
  self.tray=QSystemTrayIcon(self.windowIcon(),self);menu=QMenu();show=menu.addAction('显示控制面板');show.triggered.connect(self.show_full);mini_action=menu.addAction('迷你曲线窗口');mini_action.triggered.connect(self.show_mini);exit=menu.addAction('退出并恢复设备配置');exit.triggered.connect(self.quit_app);self.tray.setContextMenu(menu);self.tray.activated.connect(lambda reason:self.show_preferred() if reason==QSystemTrayIcon.DoubleClick else None)
  self.quitting=False
  if not preview:self.tray.show();self.ctrl.start()
  updates=QPushButton('版本与更新');updates.clicked.connect(lambda:self.check_updates(False));av.addWidget(updates)
  if not preview:
   try:update_owner.write_owner(ROOT);QApplication.instance().aboutToQuit.connect(lambda:update_owner.clear_owner(ROOT))
   except OSError as error:logging.warning('update owner record unavailable: %s',error)
  if not preview:QTimer.singleShot(2500,lambda:self.check_updates(True))
  self.timer=QTimer(self);self.timer.timeout.connect(self.refresh);self.timer.start(500)
 def check_updates(self,automatic=False):
  if self.preview:return
  try:subprocess.Popen([str(ENTRY),'--update-auto' if automatic else '--check-updates','--owner-pid',str(os.getpid())],creationflags=getattr(subprocess,'CREATE_NO_WINDOW',0))
  except OSError as error:
   if not automatic:QMessageBox.warning(self,'无法检查更新',str(error))
 def set_pinned(self,value):
  self.pinned=bool(value)
  for window in [self]+([self.mini] if getattr(self,'mini',None) else []):
   visible=window.isVisible();geometry=window.saveGeometry();state=window.windowState();window.setWindowFlag(Qt.WindowStaysOnTopHint,self.pinned);window.restoreGeometry(geometry)
   button=window.pin;button.blockSignals(True);button.setChecked(self.pinned);button.blockSignals(False)
   if visible:window.setWindowState(state);window.show()
  if not self.preview:save_window_preferences(pinned=self.pinned)
 def show_full(self):
  if getattr(self,'mini',None):self.mini.hide()
  if not self.preview:save_window_preferences(mode='full')
  self.showNormal();self.raise_();self.activateWindow()
 def show_preferred(self):
  try:mode=json.loads((ROOT/'window.json').read_text(encoding='utf8')).get('mode')
  except (OSError,ValueError):mode='mini'
  if mode=='mini':self.show_mini()
  else:self.show_full()
 def show_mini(self):
  if not self.preview:save_window_preferences(mode='mini')
  if not getattr(self,'mini',None):self.mini=MiniCurve(self)
  self.mini.curve.points=copy.deepcopy(self.graph.points);self.mini.showNormal();self.mini.raise_();self.mini.activateWindow();self.hide()
 def mini_curve_changed(self,points):
  self.graph.points=copy.deepcopy(points);self.graph.update();self.populate_curve(points)
 def populate_curve(self,points):
  self.table.setRowCount(len(points))
  for i,(t,r) in enumerate(points):
   temp=QSpinBox();temp.setRange(20,105);temp.setButtonSymbols(QSpinBox.NoButtons);temp.setValue(t);rpm=QSpinBox();rpm.setRange(600,4800);rpm.setSingleStep(50);rpm.setButtonSymbols(QSpinBox.NoButtons);rpm.setValue(r);self.table.setCellWidget(i,0,temp);self.table.setCellWidget(i,1,rpm);temp.valueChanged.connect(self.table_curve_changed);rpm.valueChanged.connect(self.table_curve_changed)
 def curve_changed(self,points):
  self.populate_curve(points)
  if getattr(self,'mini',None):self.mini.curve.points=copy.deepcopy(points);self.mini.curve.update()
 def table_curve_changed(self):
  points=[[self.table.cellWidget(i,j).value() for j in range(2)] for i in range(self.table.rowCount())]
  cfg=copy.deepcopy(self.cfg);cfg['curve']=points
  try:validate(cfg)
  except ValueError:return
  self.graph.points=points;self.graph.update()
  if getattr(self,'mini',None):self.mini.curve.points=copy.deepcopy(points);self.mini.curve.update()
 def read_startup_state(self):
  try:return startup.enabled()
  except Exception as exc:
   logging.exception('Read startup task');self.autostart.setToolTip('无法读取自启动状态：'+str(exc));return False
 def change_startup(self,checked):
  try:startup.set_enabled(checked);self.autostart.setToolTip('登录 Windows 后约 15 秒在托盘运行' if checked else '已关闭登录自启动')
  except Exception as exc:
   logging.exception('Change startup task');self.autostart.blockSignals(True);self.autostart.setChecked(self.read_startup_state());self.autostart.blockSignals(False);QMessageBox.warning(self,'自启动设置失败',str(exc) or type(exc).__name__)
 def refresh_color(self):self.color.setStyleSheet('background:'+self.cfg['color']+';color:white;font-size:24px;border:2px solid #409eff')
 def pick_color(self):
  c=QColorDialog.getColor(QColor(self.cfg['color']),self,'选择灯光颜色')
  if c.isValid():self.cfg['color']=c.name();self.color.setText(c.name().upper());self.refresh_color()
 def apply_cooling(self):
  try:
   cfg=copy.deepcopy(self.cfg);cfg['mode']='auto' if self.mode.currentIndex()==0 else 'manual';cfg['manual_rpm']=self.manual.value();cfg['stop_below_40']=self.stop_low.isChecked();cfg['curve']=[[self.table.cellWidget(i,j).value() for j in range(2)] for i in range(self.table.rowCount())];validate(cfg);self.ctrl.configure(cfg);self.cfg=cfg;self.graph.points=copy.deepcopy(cfg['curve']);self.graph.update();self.message.setText('设置已保存，后台正在应用。')
  except Exception as e:QMessageBox.warning(self,'设置未保存',str(e))
 def apply_light(self):
  self.cfg['light_on']=self.light_on.isChecked();self.cfg['light_dirty']=True;self.ctrl.configure(self.cfg,light=True);self.message.setText('灯光设置已保存，后台正在应用。')
 def refresh(self):
  s=self.ctrl.snapshot()
  self.screen_panel.refresh(s)
  values=[s.get('cpu'),s.get('gpu')]
  self.graph.temp=max(values) if s['connected'] and all(v is not None for v in values) else None
  self.graph.rpm=s.get('rpm') if s['connected'] else None;self.graph.update()
  if getattr(self,'mini',None):
   self.mini.curve.temp=self.graph.temp;self.mini.curve.rpm=self.graph.rpm;self.mini.curve.update();cpu_text='—' if s.get('cpu') is None else f"{s['cpu']:.1f}";gpu_text='—' if s.get('gpu') is None else f"{s['gpu']:.1f}";self.mini.info.setText(f'CPU {cpu_text}° · GPU {gpu_text}°')
  for label,key in zip(self.metrics,['rpm','cpu','gpu']):label.setText('—' if s[key] is None else (str(round(s[key])) if key=='rpm' else f'{s[key]:.1f}'))
  self.device.setText('BRB02 · USB 已连接' if s['connected'] else 'USB · 重连中')
  target='—' if s['target'] is None else str(s['target'])+' RPM';self.message.setText(s['message']+'  |  目标：'+target)
  admin=ctypes.windll.shell32.IsUserAnAdmin()!=0
  self.details.setText('设备接口：BRB02 / E2B7:7001\n固件：'+s['firmware']+'\n启动权限：'+('管理员' if admin else '普通权限（CPU 温度可能无法读取）')+'\n配置与日志：'+str(ROOT))
  self.tray.setToolTip('黑鲨散热控制 · '+str(s['rpm'] or '—')+' RPM')
 def nativeEvent(self,eventType,message):
  hit=border_hit(self,eventType,message)
  return (True,hit) if hit is not None else super().nativeEvent(eventType,message)
 def closeEvent(self,event):
  if self.quitting:event.accept();return
  if self.preview:event.accept();return
  event.ignore();self.hide();self.tray.showMessage('黑鲨散热控制','后台温控继续运行，双击托盘图标打开。',QSystemTrayIcon.Information,2500)
 def quit_app(self):
  self.quitting=True;self.timer.stop();self.message.setText('正在恢复设备设置…');self.ctrl.stop();self.ctrl.join(timeout=20);self.tray.hide();QApplication.quit()
def main():
  ctypes.windll.shell32.SetCurrentProcessExplicitAppUserModelID('BlackShark.CustomController')
  app=QApplication(sys.argv);app.setWindowIcon(QIcon(str(ASSETS/'app.ico')));QFontDatabase.addApplicationFont("C:/Windows/Fonts/msyh.ttc");QFontDatabase.addApplicationFont("C:/Windows/Fonts/segoeui.ttf");app.setFont(QFont("Microsoft YaHei",10));app.setQuitOnLastWindowClosed(False)
  app.setStyleSheet('''QWidget{background:#090b10;color:#e5edfa;font-family:"Microsoft YaHei";font-size:13px} QGroupBox{background:#11151d;border:1px solid #263244;border-radius:12px;margin-top:10px;padding:18px 12px 8px} QGroupBox::title{subcontrol-origin:margin;left:18px;color:#9aacc4} QLabel{background:transparent} QPushButton{background:#15365c;border:1px solid #2867a5;border-radius:7px;padding:11px;color:#e5f1ff} QPushButton:hover{background:#20518a} QComboBox,QSpinBox{background:#141c28;border:1px solid #33465f;border-radius:5px;padding:7px} QTabWidget::pane{border:1px solid #263244;border-radius:8px} QTabBar::tab{background:#11151d;padding:12px 28px;border-bottom:2px solid transparent} QTabBar::tab:selected{color:#409eff;border-bottom:2px solid #409eff} QTableWidget{background:#101722;gridline-color:#263244;border:1px solid #263244} QHeaderView::section{background:#192536;border:none;padding:6px} QMenu{background:#11151d} QCheckBox{padding:12px 0}''')
  preview=any(flag in sys.argv for flag in ('--preview','--mini-preview','--screen-preview'))
  ctypes.windll.kernel32.CreateMutexW.restype=ctypes.c_void_p
  ctypes.windll.kernel32.CloseHandle.argtypes=[ctypes.c_void_p]
  mutex=ctypes.windll.kernel32.CreateMutexW(None,False,'Local\\BlackSharkCustomController')
  if not mutex and not preview:
   QMessageBox.warning(None,'无法获取设备控制权','无法创建单实例锁，请使用与旧程序相同的管理员权限启动。');return
  if ctypes.windll.kernel32.GetLastError()==183 and not preview:
   if '--tray' not in sys.argv:QMessageBox.information(None,'已在运行','程序已在后台运行，请双击托盘中的蓝色图标。')
   return
  stopped=[]
  if not preview:
   try:
    running=vendor_processes()
    if running:
     if '--tray' not in sys.argv:
      answer=QMessageBox.question(None,'散热器正在被官方后台使用','关闭官方 BRB02 后台后启动本工具？\n退出本工具时会恢复该后台。',QMessageBox.Yes|QMessageBox.No,QMessageBox.Yes)
      if answer!=QMessageBox.Yes:return
     stopped=stop_vendor_processes(running)
   except Exception as exc:QMessageBox.warning(None,'设备正在使用中',str(exc));return
  try:win=Window(preview)
  except Exception:
   restore_vendor_processes(stopped)
   raise
  if preview:win.show()
  elif '--tray' not in sys.argv:win.show_preferred()
  if preview:
   if '--screen-preview' in sys.argv:win.tabs.setCurrentWidget(win.screen_panel)
   try:win.ctrl.status.update(json.loads((ROOT/'runtime-status.json').read_text(encoding='utf8')));win.refresh()
   except (OSError,ValueError):pass
   if '--mini-preview' in sys.argv:
    win.show_mini();win.refresh();app.processEvents();win.mini.grab().save(str(ROOT/'迷你曲线预览.png'))
   else:app.processEvents();win.grab().save(str(ROOT/('小屏幕预览.png' if '--screen-preview' in sys.argv else '界面预览.png')))
   return
  try:app.exec()
  finally:
   restore_vendor_processes(stopped)
   ctypes.windll.kernel32.CloseHandle(mutex)
if __name__=='__main__':main()
