import unittest,copy
from control import DEFAULT,desired,validate,parse_report,smooth_target,continuous_payload,QuietStop,ThermalPolicy
class ControlTests(unittest.TestCase):
 def test_hottest_sensor(self):
  c=copy.deepcopy(DEFAULT);self.assertEqual(desired(c,70,45,0),2800);self.assertEqual(desired(c,45,70,0),2800)
 def test_missing_stale_and_hot(self):
  for cpu,gpu,age in [(None,40,0),(40,None,0),(40,40,9),(90,40,0),(float('nan'),40,0)]:self.assertEqual(desired(DEFAULT,cpu,gpu,age),4800)
 def test_manual(self):
  c=copy.deepcopy(DEFAULT);c['mode']='manual';self.assertEqual(desired(c,None,None,20),3500)
 def test_bad_curve(self):
  c=copy.deepcopy(DEFAULT);c['curve'][1]=[30,2200]
  with self.assertRaises(ValueError):validate(c)
 def test_continuous_interpolation(self):
  self.assertEqual(desired(DEFAULT,62.5,40,0),2050)
  self.assertEqual(desired(DEFAULT,40,62.5,0),2050)
  self.assertEqual(desired(DEFAULT,55.01,40,0),1401)
  self.assertEqual(desired(DEFAULT,10,10,0),600)
 def test_smooth_and_emergency(self):
  self.assertEqual(smooth_target(3000,4000,1),3080)
  self.assertEqual(smooth_target(3000,2000,1),2940)
  self.assertEqual(smooth_target(3000,3020,1),3000)
  self.assertEqual(smooth_target(1500,4800,0.1,True),4800)
 def test_native_curve_payload(self):
  import struct
  b=continuous_payload(2750)
  self.assertEqual(b[:3],bytes([0,1,1]))
  self.assertEqual([struct.unpack_from('<BH',b,i) for i in range(3,15,3)],[(20,2750),(45,2750),(70,2750),(100,2750)])
 def test_quiet_stop_hysteresis(self):
  gate=QuietStop()
  self.assertFalse(gate.update(0,35,True,False))
  self.assertFalse(gate.update(19,35,True,False))
  self.assertTrue(gate.update(20,35,True,False))
  self.assertTrue(gate.update(21,41,True,False))
  self.assertFalse(gate.update(22,42,True,False))
  gate.update(30,35,True,False);self.assertTrue(gate.update(50,35,True,False))
  self.assertFalse(gate.update(51,None,True,True))
 def test_variable_curve_points(self):
  c=copy.deepcopy(DEFAULT);self.assertEqual(len(c['curve']),8);validate(c)
  c['curve'].insert(2,[45,800]);validate(c)
  self.assertEqual(len(c['curve']),9)
 def test_single_spike_is_ignored(self):
  policy=ThermalPolicy()
  for t,temp in [(0,70),(2,70),(4,70),(6,95),(8,70),(10,70)]:
   filtered,emergency,_=policy.update(t,t,temp,55)
   self.assertFalse(emergency);self.assertLessEqual(filtered,70)
 def test_sustained_and_critical_heat(self):
  p=ThermalPolicy();self.assertFalse(p.update(0,0,91,60)[1]);self.assertFalse(p.update(2,2,91,60)[1]);self.assertTrue(p.update(4,4,91,60)[1])
  p=ThermalPolicy();self.assertTrue(p.update(0,0,98,60)[1])
 def test_duplicate_read_does_not_confirm_spike(self):
  p=ThermalPolicy();p.update(0,10,91,60);self.assertFalse(p.update(6,10,91,60)[1])
 def test_recovery_is_faster(self):
  p=ThermalPolicy();p.update(0,0,95,60);p.update(2,2,95,60);p.update(4,4,95,60)
  speed=4800
  for t in range(6,38,2):
   temp,urgent,recovered=p.update(t,t,70,55);speed=smooth_target(speed,desired(DEFAULT,temp,temp,0),2,urgent,recovered)
  self.assertLess(speed,3000);self.assertFalse(urgent)
 def test_six_sample_trimmed_mean(self):
  p=ThermalPolicy()
  for i,(cpu,gpu) in enumerate(zip([60,61,62,63,64,95],[50,50,50,50,90,50])):p.update(i*0.5,i,cpu,gpu)
  self.assertEqual(p.cpu,62);self.assertEqual(p.gpu,50)
  p.update(3,6,61,50);self.assertAlmostEqual(p.cpu,62.2);self.assertEqual(len(p.cpu_samples),6)
 def test_drop_only_one_maximum_and_warmup(self):
  p=ThermalPolicy();p.update(0,0,80,50);self.assertEqual(p.cpu,80)
  for i,v in enumerate([80,70,70,70,70],1):p.update(i*.5,i,v,50)
  self.assertEqual(p.cpu,72)
 def test_frames(self):
  b=bytes.fromhex('00a50706880e0149');self.assertEqual(parse_report(b),(6,bytes.fromhex('880e01')));self.assertIsNone(parse_report(b[:-1]+b'\x00'));self.assertIsNone(parse_report(b[:5]));self.assertEqual(parse_report(bytes.fromhex('00a50901332e302e336f')),(1,b'3.0.3'))
if __name__=='__main__':unittest.main()
