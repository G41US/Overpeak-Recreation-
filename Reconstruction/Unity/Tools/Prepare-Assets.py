"""Prepare an unpacked Android asset tree from the supplied OverPeak 0.72 XAPK."""
import hashlib, pathlib, sys, zipfile, tempfile, shutil
def require(ok,detail):
    if not ok: raise ValueError(detail)
def process(source,dest):
    dest=pathlib.Path(dest).resolve()
    require(not dest.exists(),'Choose a new output folder')
    with tempfile.TemporaryDirectory(dir=dest.parent) as tmp, zipfile.ZipFile(source) as package:
        out=pathlib.Path(tmp)/'Android'
        for name,sha in [
          ('com.rusergames.overpeak.apk','7a5a91d07ce871c9d8ed463f5a70b6e2197848558ce0e27b63edde2ce8faa645'),
          ('config.arm64_v8a.apk','8e29d83ce225567b67193ba7b117d2fb6347f89792e14abc9ec94ab5f2cdc48c')]:
            apk=pathlib.Path(tmp)/name
            require(package.getinfo(name).file_size<350000000,'Unexpected file size')
            digest=hashlib.sha256()
            with package.open(name) as src,apk.open('wb') as f:
                for block in iter(lambda:src.read(1048576),b''):
                    digest.update(block);f.write(block)
            require(digest.hexdigest()==sha,'Incorrect build: '+name)
            with zipfile.ZipFile(apk) as z:
                for info in z.infolist():
                    if not info.filename.startswith(('assets/','lib/arm64-v8a/')) or info.is_dir():continue
                    target=(out/info.filename).resolve()
                    require(out in target.parents,'Invalid path')
                    target.parent.mkdir(exist_ok=True,parents=True)
                    with z.open(info) as src,target.open('xb') as f:shutil.copyfileobj(src,f)
        for path in ('assets/bin/Data/data.unity3d','assets/bin/Data/Managed/Metadata/global-metadata.dat','lib/arm64-v8a/libil2cpp.so'):
            require((out/path).stat().st_size>0,path)
        out.rename(dest)
        print('Prepared',sum(1 for p in dest.rglob('*') if p.is_file()),'files at',dest)
if __name__=='__main__':
    if len(sys.argv)!=3:raise SystemExit('python Prepare-Assets.py source.xapk new-directory')
    process(sys.argv[1],sys.argv[2])
