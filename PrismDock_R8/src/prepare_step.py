"""Optional. With cadquery-ocp-novtk 7.9.3.1.1 installed in a separate Python environment:
python prepare_step.py <path to WT9932P4C61-TINY_3D_V1.1.step>
Rebuild the mesh cache next to this file from the exact V1.1 board assembly.
"""
from OCP.BRepMesh import BRepMesh_IncrementalMesh
from OCP.TopoDS import TopoDS_Iterator, TopoDS
from OCP.TopLoc import TopLoc_Location
from OCP.TopExp import TopExp_Explorer
from OCP.TopAbs import TopAbs_FACE,TopAbs_REVERSED
from pathlib import Path
import gzip,json
from OCP.BRep import BRep_Tool
from OCP.STEPControl import STEPControl_Reader
from OCP.IFSelect import IFSelect_RetDone
import hashlib,sys
source=Path(sys.argv[1])
if hashlib.sha256(source.read_bytes()).hexdigest()!='b7f50d5ba22343ea007a12eebbf73c71754c85d98095c100a4edb330d6987f61':
    raise ValueError('Different STEP revision. Check the component numbers and coordinate system first.')
r=STEPControl_Reader()
assert r.ReadFile(str(source))==IFSelect_RetDone
assert r.TransferRoots()>0
s=r.OneShape()
it=TopoDS_Iterator(s)
out=[]
i=0
while it.More():
 t=it.Value()
 it.Next()
 this=i;i+=1
 if not t.NbChildren():continue
 BRepMesh_IncrementalMesh(t,.042,False,.42,True)
 xp=TopExp_Explorer(t,TopAbs_FACE)
 verts={}; faces=[]
 while xp.More():
  face=TopoDS.Face_s(xp.Current())
  xp.Next()
  loc=TopLoc_Location()
  tt=BRep_Tool.Triangulation_s(face,loc)
  if not tt: continue
  tr=loc.Transformation()
  ids=[-1]
  for j in range(1,tt.NbNodes()+1):
   p=tt.Node(j).Transformed(tr)
   key=(round(-p.Y()-6.32888,5),round(p.X()+16.62055,5),round(p.Z(),5))
   ids.append(verts.setdefault(key,len(verts)))
  for j in range(1,tt.NbTriangles()+1):
   a,b,c=(ids[v] for v in tt.Triangle(j).Get())
   if a==b or a==c or b==c:continue
   faces.append((c,b,a) if face.Orientation()==TopAbs_REVERSED else (a,b,c))
 if not faces:continue
 print(this,len(verts),len(faces),[(min(q),max(q)) for q in zip(*verts)],flush=True)
 out.append([this,list(verts),faces])
assert len(out)==65
with gzip.open(Path(__file__).with_name('WT9932P4C61-TINY_V1.1.json.gz'),'wt',compresslevel=5) as f:json.dump(out,f,separators=(',',':'))
