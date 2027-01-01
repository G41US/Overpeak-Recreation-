#!/usr/bin/env python3
"""Transport scenery routes: MTA GTFS J line bridge segment, water routes checked against NYC land triangles.
No schedules, real-time services, or full railway/flight-network claims.
"""
import csv,io,json,math,struct,urllib.request,zipfile,zlib,hashlib
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]; NYC=ROOT/'Unity/Assets/Resources/NYC'
KX=111320*math.cos(math.radians(40.758)); KZ=110540
def xy(lat,lon):return ((lon+73.9855)*KX,(lat-40.758)*KZ)
class R:
 def __init__(self,b):self.b=b;self.i=0
 def u(self):v=self.b[self.i];self.i+=1;return v
 def v(self):
  v=s=0
  while 1:
   b=self.u();v|=(b&127)<<s
   if b<128:return v
   s+=7
 def z(self):
  n=self.v();return (n>>1)^-(n&1)
 def pts(self,n,scale):
  x=z=0;a=[]
  for i in range(n):x+=self.z();z+=self.z();a.append((x*scale,z*scale))
  return a
def land():
 r=R((NYC/'land.bytes').read_bytes());tri=[]
 for _ in range(r.v()):
  r.u();p=r.pts(r.v(),1)
  for __ in range(r.v()):tri.append(tuple(p[r.v()] for i in range(3)))
 assert r.i==len(r.b);return tri
def inside(x,z,t):
 a,b,c=t
 if not (min(a[0],b[0],c[0])<=x<=max(a[0],b[0],c[0]) and min(a[1],b[1],c[1])<=z<=max(a[1],b[1],c[1])):return False
 cross=lambda a,b:(b[0]-a[0])*(z-a[1])-(b[1]-a[1])*(x-a[0])
 s=[cross(a,b),cross(b,c),cross(c,a)];return min(s)>=-1e-5 or max(s)<=1e-5
def wet(p,tri,r=20):return all(not any(inside(p[0]+dx,p[1]+dz,t) for t in tri) for dx,dz in [(0,0),(r,0),(-r,0),(0,r),(0,-r)])
def samples(p,q,spacing):
 n=max(1,math.ceil(math.dist(p,q)/spacing))
 return [tuple(a+(b-a)*i/n for a,b in zip(p,q)) for i in range(n+1)]
def roads():
 b=(NYC/'city.bytes').read_bytes();names=(NYC/'names.txt').read_text().split('\n');found=[]
 for i in range(struct.unpack_from('<i',b,4)[0]):
  tx,tz,off,size,raw,*_=struct.unpack_from('<hhiiiii',b,8+24*i)
  if not size or not (-4<=tx<=6 and -14<=tz<=-7):continue
  r=R(zlib.decompress(b[off:off+size],-15))
  for j in range(r.v()):
   n=r.u();r.u();r.u();r.v();r.v();r.u();r.pts(n,.1)
  for j in range(r.v()):
   c,w,flags,name,n=r.u(),r.u(),r.u(),r.v(),r.u();p=r.pts(n,.1);h=[r.v()*.1 for k in p] if flags&2 else [0]*n
   if names[name]=='Williamsburg Bridge' and flags&2:
    pts=[(x+512*tx,z+512*tz,h[k]) for k,(x,z) in enumerate(p)]
    found.extend(zip(pts,pts[1:]))
 return found
def near(p,seg):
 a,b=seg;dx=b[0]-a[0];dz=b[1]-a[1];m=dx*dx+dz*dz
 if m<.01:return 1e9,0
 t=max(0,min(1,((p[0]-a[0])*dx+(p[1]-a[1])*dz)/m))
 return math.hypot(p[0]-a[0]-t*dx,p[1]-a[1]-t*dz),a[2]+(b[2]-a[2])*t
def main():
 src='https://rrgtfsfeeds.s3.amazonaws.com/gtfs_subway.zip'
 raw=urllib.request.urlopen(src,timeout=60).read();z=zipfile.ZipFile(io.BytesIO(raw));shape=[]
 for row in csv.DictReader(io.TextIOWrapper(z.open('shapes.txt'))):
  if row['shape_id']=='J..N40R':shape.append((int(row['shape_pt_sequence']),xy(float(row['shape_pt_lat']),float(row['shape_pt_lon']))))
 shape=[p for _,p in sorted(shape)];bridge=roads();tri=land()
 assert bridge and shape
 candidate=[]
 for a,b in zip(shape,shape[1:]):
  if not (-2000<a[0]<3500 and -7000<a[1]<-4000 and -2000<b[0]<3500 and -7000<b[1]<-4000):continue
  for p in samples(a,b,12):
   dist,y=min(near(p,s) for s in bridge)
   if dist<24 and y>22 and wet(p,tri,10):candidate.append([p[0],y+.35,p[1]])
 print('rail candidates',len(candidate),candidate[:2],candidate[-2:])
 # Keep contiguous section only (bridge between shores). Route ends are offstage turnaround/fade.
 groups=[]
 for p in candidate:
  if not groups or math.dist(p,groups[-1][-1])>28:groups.append([p])
  elif math.dist(p,groups[-1][-1])>1:groups[-1].append(p)
 rail=max(groups,key=len)
 assert len(rail)>15
 out=[dict(kind='Train',name='Williamsburg Bridge J corridor',points=[round(v,3) for p in rail for v in p])]
 # The paths are authored scenery routes, not official ferry paths. Every sample and ±20m clearance verified against base land.
 boats=[('Hudson River',[(40.735,-74.019),(40.750,-74.018),(40.765,-74.016),(40.780,-74.014)]),
        ('Upper Bay',[(40.681,-74.045),(40.694,-74.033),(40.702,-74.025),(40.720,-74.022)]),
        ('East River',[(40.715,-73.973),(40.731,-73.965),(40.746,-73.958),(40.756,-73.956)])]
 for name,way in boats:
  pts=[xy(*p) for p in way]; good=[]
  for a,b in zip(pts,pts[1:]):
   for p in samples(a,b,12):
    if wet(p,tri):good.append(p)
    else:good.append(None)
  groups=[]
  for p in good:
   if p is None:groups.append([]);continue
   if not groups:groups.append([])
   if not groups[-1] or math.dist(p,groups[-1][-1])>1:groups[-1].append(p)
  route=max(groups,key=len)
  if len(route)<15:print('SKIP no clear water corridor',name);continue
  out.append(dict(kind='Boat',name=name,points=[round(v,3) for p in route for v in (p[0],-1.2,p[1])]))
  print(name,len(route),'clear samples',route[0],route[-1])
 # Deliberately fictional scenic air loops at 1000m, above tallest rendered landmark. Not actual routes/schedules.
 for name,kind,h,way in [('Skyline airliner','Airliner',1050,[(40.70,-74.05),(40.70,-73.94),(40.81,-73.91),(40.84,-74.02)]),
 ('Skyline helicopter','Helicopter',820,[(40.72,-74.025),(40.76,-74.01),(40.80,-73.95),(40.75,-73.94)]),
 ('Harbor biplane','Biplane',700,[(40.665,-74.06),(40.69,-74.018),(40.705,-74.045),(40.68,-74.08)])]:
  pts=[xy(*p) for p in way]
  out.append(dict(kind=kind,name=name,points=[round(v,3) for p in pts for v in (p[0],h,p[1])]))
 data=dict(version=1,source='MTA static subway GTFS shapes J..N40R '+hashlib.sha256(raw).hexdigest()+'; NYC land and road pack; authored scenic air/water routes',routes=out)
 (NYC/'transport_routes.json').write_text(json.dumps(data,separators=(',',':')))
 print([(r['name'],len(r['points'])//3) for r in out])
if __name__=='__main__':main()
