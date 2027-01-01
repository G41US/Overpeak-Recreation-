#!/usr/bin/env python3
"""Restore the exact R5 asset packs into the R6 source. No network needed."""
from pathlib import Path
import hashlib, zipfile, tarfile, tempfile, shutil, re, sys, subprocess
ROOT=Path(__file__).resolve().parent
def assemble(name, temp):
    dst=temp/name
    parts=sorted((ROOT/'AssetPacks').glob(name+'.part-*'))
    if not parts: raise RuntimeError(f'Missing {name} chunks; clone the whole branch.')
    with dst.open('wb') as out:
        for part in parts:
            with part.open('rb') as f: shutil.copyfileobj(f,out)
    hashes=dict((n,h) for h,n in (l.split() for l in (ROOT/'AssetPacks'/'SHA256SUMS').read_text().splitlines()))
    if hashlib.sha256(dst.read_bytes()).hexdigest()!=hashes[name]: raise RuntimeError(f'{name} checksum mismatch')
    return dst
def copy_missing(src,dst):
    for f in src.rglob('*'):
        if f.is_file():
            dest=dst/f.relative_to(src)
            if not dest.exists():
                dest.parent.mkdir(parents=True,exist_ok=True)
                shutil.copy2(f,dest)
with tempfile.TemporaryDirectory() as d:
    temp=Path(d)
    unity=assemble('Unity-R5.zip',temp);browser=assemble('Browser-R5.tar.gz',temp)
    with zipfile.ZipFile(unity) as z:
        z.extractall(temp/'unity')
    with tarfile.open(browser,'r:gz') as t:
        # R5 pack is explicitly checked and only contains static files.
        if any(m.issym() or m.islnk() or Path(m.name).is_absolute() or '..' in Path(m.name).parts for m in t.getmembers()):
            raise RuntimeError('Unexpected archive path')
        t.extractall(temp/'browser')
    src=temp/'unity'/'Project';site=temp/'browser'/'dist'
    if '--r5' in sys.argv:
        target=ROOT/'Checkpoint-R5'
        if target.exists(): raise RuntimeError('Checkpoint-R5 exists; move it before restoring.')
        shutil.copytree(src,target/'Unity');shutil.copytree(site,target/'Browser')
        print('Exact R5 checkpoint restored in Checkpoint-R5.')
    else:
        subprocess.run([sys.executable,str(ROOT/'Tools/restore_recovered_hero.py')],check=True)
        dist=ROOT/'Browser'/'dist';copy_missing(site,dist)
        lines=[l for l in (site/'index.html').read_text().splitlines(keepends=True) if len(l)>100000]
        template=(ROOT/'Browser'/'index.template.html').read_text()
        if len(lines)!=5: raise RuntimeError('Unexpected embedded asset layout')
        result=re.sub(r'/\*__ASSET_LINE_(\d+)__\*/\n',lambda m:lines[int(m.group(1))],template)
        if '__ASSET_LINE_' in result: raise RuntimeError('Failed to resolve all browser data')
        (dist/'index.html').write_text(result)
        print('Recovered hero ready for New York in Unity; original R6 browser preview ready in Browser/dist. R5 checkpoint unchanged.')
