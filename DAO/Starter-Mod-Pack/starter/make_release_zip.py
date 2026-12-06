# Packs the starter folder into one shareable ZIP (root folder = pack name).
import os, sys, zipfile, time
src = sys.argv[1]; out = sys.argv[2]; root = sys.argv[3]
STORE = ('.zip', '.rar', '.7z', '.dazip', '.override', '.gfx', '.exe', '.dll')
tmp = out + '.part'
n = 0
with zipfile.ZipFile(tmp, 'w', allowZip64=True) as z:
    for d, dirs, files in os.walk(src):
        dirs.sort()
        for f in sorted(files):
            p = os.path.join(d, f)
            rel = os.path.relpath(p, src).replace(os.sep, '/')
            arc = root + '/' + rel
            big = os.path.getsize(p) > 20 * 1024 * 1024
            ct = zipfile.ZIP_STORED if (f.lower().endswith(STORE) or big) else zipfile.ZIP_DEFLATED
            z.write(p, arc, compress_type=ct)
            n += 1
os.replace(tmp, out)
print('files', n, 'bytes', os.path.getsize(out))
