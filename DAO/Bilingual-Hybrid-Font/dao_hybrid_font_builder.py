#!/usr/bin/env python3
"""Build a local DAO GFx hybrid from your own game resources and a TrueType font.
Usage: py dao_hybrid_font_builder.py guiexport.erf fonts_en-us.gfx LXGWWenKai-Medium.ttf
Requires: py -m pip install fonttools
Writes hybrid_output/fonts_en-us.gfx; never changes the input files.
"""
import argparse
import struct as S
import zlib
from pathlib import Path
from fontTools.ttLib import TTFont
from fontTools.pens.basePen import BasePen


def require(condition, msg):
    if not condition:
        raise ValueError(msg)


def extract(erf):
    require(erf[:16].decode('utf-16le') == 'ERF V2.0', 'Unexpected ERF version')
    n = S.unpack_from('<I', erf, 16)[0]
    for i in range(n):
        p = 32 + 72*i
        name = erf[p:p+64].decode('utf-16le').split('\0')[0]
        if name == 'fonts_en-us.gfx':
            o, length = S.unpack_from('<II', erf, p+64)
            require(o+length <= len(erf), 'Invalid ERF entry')
            return erf[o:o+length]
    raise ValueError('fonts_en-us.gfx not found')


def unpack_gfx(b):
    require(b[:3] in (b'CFX', b'GFX'), 'Unexpected GFX signature')
    d = zlib.decompress(b[8:]) if b[:3] == b'CFX' else b[8:]
    declared=S.unpack_from('<I',b,4)[0]-8
    require(0<declared<=len(d), 'GFX length mismatch')
    d=d[:declared]
    p = (5 + 4*(d[0]>>3)+7)//8 + 4
    header = d[:p]; tags = []
    while p < len(d):
        k, = S.unpack_from('<H',d,p); p+=2
        t, n = k>>6,k&63
        if n==63:
            n, = S.unpack_from('<I',d,p); p+=4
        require(p+n <= len(d), 'Invalid tag length')
        tags.append((t,d[p:p+n]));p+=n
    require(tags[-1][0]==0, 'Missing End tag')
    return b[3], header, tags


def pack_gfx(version, header, tags):
    parts=[header]
    for t,b in tags:
        parts.append(S.pack('<H',(t<<6)|min(63,len(b))))
        if len(b)>=63: parts.append(S.pack('<I',len(b)))
        parts.append(b)
    d=b''.join(parts)
    return b'CFX'+bytes([version])+S.pack('<I',len(d)+8)+zlib.compress(d,9)


def parse_font(b):
    id,flags,lang,n=S.unpack_from('<HBBB',b)
    require(flags==0x8c, 'Unexpected font flags')
    p=5+n
    count,=S.unpack_from('<H',b,p);p+=2
    offs=S.unpack_from(f'<{count+1}I',b,p)
    require(offs[0]==4*(count+1), 'Unexpected glyph offset')
    shapes=[b[p+offs[i]:p+offs[i+1]] for i in range(count)]
    q=p+offs[-1]
    codes=S.unpack_from(f'<{count}H',b,q);q+=2*count
    require(list(codes)==sorted(set(codes)), 'Unsorted glyphs')
    metrics=b[q:q+6];q+=6
    advances=S.unpack_from(f'<{count}h',b,q);q+=2*count
    rects=[]
    for i in range(count):
        n=(5+4*(b[q]>>3)+7)//8
        rects.append(b[q:q+n]);q+=n
    nk,=S.unpack_from('<H',b,q)
    require(q+2+6*nk==len(b),'Invalid kerning table')
    return id, b[:p-2], metrics, dict(zip(codes,zip(shapes,advances,rects))), b[q:]


class Bits:
    def __init__(self): self.parts=[]
    def u(self,n,v):
        if n:
            require(0<=v<(1<<n),'Bit value out of range')
            self.parts.append(format(v,f'0{n}b'))
    def s(self,n,v): self.u(n,v&((1<<n)-1))
    def bytes(self):
        s=''.join(self.parts);s+='0'*((-len(s))%8)
        return int(s,2).to_bytes(len(s)//8,'big') if s else b''


def sbits(*vals):
    return max(1,*(v.bit_length()+1 if v>=0 else (~v).bit_length()+1 for v in vals))


def style(w,flags,point=None,f0=None,f1=None):
    w.u(1,0);w.u(5,flags)
    if flags&1:
        n=sbits(*point);w.u(5,n)
        for v in point:w.s(n,v)
    if flags&2:w.u(1,f0)
    if flags&4:w.u(1,f1)


def line(w,dx,dy):
    if not dx and not dy:return
    n=max(2,sbits(dx,dy));require(n<=17,'Line too large')
    w.u(1,1);w.u(1,1);w.u(4,n-2);w.u(1,1)
    w.s(n,dx);w.s(n,dy)


def quad(w,dx,dy,ax,ay):
    n=max(2,sbits(dx,dy,ax,ay));require(n<=17,'Curve too large')
    w.u(1,1);w.u(1,0);w.u(4,n-2)
    for v in (dx,dy,ax,ay):w.s(n,v)


def end(w):w.u(6,0);return w.bytes()


class GlyphPen(BasePen):
    def __init__(self,gs,scale):
        super().__init__(gs);self.scale=scale;self.w=Bits();self.w.u(8,0x10)
        self.pos=(0,0);self.start=(0,0);self.begun=False
    def pt(self,p):return round(p[0]*self.scale),round(-p[1]*self.scale)
    def _moveTo(self,p):
        self.pos=self.start=self.pt(p)
        style(self.w,3 if not self.begun else 1,self.pos,f0=1)
        self.begun=True
    def _lineTo(self,p):
        q=self.pt(p);line(self.w,q[0]-self.pos[0],q[1]-self.pos[1]);self.pos=q
    def _qCurveToOne(self,p,q):
        c=self.pt(p);q=self.pt(q)
        quad(self.w,c[0]-self.pos[0],c[1]-self.pos[1],q[0]-c[0],q[1]-c[1]);self.pos=q
    def _closePath(self):
        line(self.w,self.start[0]-self.pos[0],self.start[1]-self.pos[1]);self.pos=self.start
    def _endPath(self):self._closePath()
    def _curveToOne(self,*args):raise ValueError('Use a TrueType glyf font (TTF), not CFF')
    def result(self):return end(self.w)


class Reader:
    def __init__(self,b):self.s=''.join(f'{v:08b}' for v in b);self.p=0
    def u(self,n):
        if n==0:return 0
        s=self.s[self.p:self.p+n];require(len(s)==n,'Truncated shape');self.p+=n;return int(s,2)
    def signed(self,n):
        v=self.u(n);return v-(1<<n) if n and v&(1<<(n-1)) else v


def scale_old_shape(b):
    """DefineFont2 (1024 em) -> DefineFont3 (20480 em), only for missing glyphs."""
    r=Reader(b);fb=r.u(4);lb=r.u(4)
    require(fb in (0,1) and lb==0,'Unexpected fallback shape style')
    w=Bits();w.u(4,fb);w.u(4,lb)
    while True:
        if r.u(1):
            straight=r.u(1);n=r.u(4)+2
            if straight:
                if r.u(1):dx,dy=r.signed(n),r.signed(n)
                elif r.u(1):dx,dy=0,r.signed(n)
                else:dx,dy=r.signed(n),0
                line(w,dx*20,dy*20)
            else:quad(w,*(r.signed(n)*20 for _ in range(4)))
        else:
            f=r.u(5)
            if not f:return end(w)
            require(not (f&24),'Unsupported fallback styles')
            w.u(1,0);w.u(5,f)
            if f&1:
                n=r.u(5);p=[r.signed(n)*20 for _ in range(2)];n=sbits(*p);w.u(5,n)
                for v in p:w.s(n,v)
            if f&2:w.u(fb,r.u(fb))
            if f&4:w.u(fb,r.u(fb))


def build_font(raw,old,tt,cache,scale=1.0):
    id, prefix, metrics, orig, kern=parse_font(raw)
    oid, _, _, prev, _=parse_font(old)
    require(id==oid,'Mismatched font ID')
    gs=tt.getGlyphSet();cmap=tt.getBestCmap();unit=20480/tt['head'].unitsPerEm*scale
    hmtx=tt['hmtx'].metrics
    glyphs=dict(orig);missing=[];new=0
    for c in sorted(set(prev)-set(orig)):
        if c in cmap:
            name=cmap[c]
            if name not in cache:
                pen=GlyphPen(gs,unit);gs[name].draw(pen)
                cache[name]=(pen.result(),round(hmtx[name][0]*unit),b'\x08\x00')
            glyphs[c]=cache[name];new+=1
        else:
            # Keep glyph coverage from 3DM if the chosen TTF has no glyph.
            shape,adv,_=prev[c]
            glyphs[c]=(scale_old_shape(shape),adv*20,b'\x08\x00')
            missing.append(c)
    codes=sorted(glyphs);n=len(codes)
    require(n<65536,'Too many glyphs')
    offsets=[4*(n+1)];shapes=[];adv=[];rects=[]
    for c in codes:
        shape,a,rect=glyphs[c];shapes.append(shape);adv.append(a);rects.append(rect);offsets.append(offsets[-1]+len(shape))
    result=b''.join([prefix,S.pack('<H',n),S.pack(f'<{n+1}I',*offsets),*shapes,S.pack(f'<{n}H',*codes),metrics,S.pack(f'<{n}h',*adv),*rects,kern])
    _,_,m,check,k=parse_font(result)
    require(m==metrics and k==kern and all(check[c]==v for c,v in orig.items()),'Original glyphs changed')
    require(set(prev)<=set(check),'Missing prior codepoints')
    print(f'Font ID {id}: {len(orig)} original glyphs unchanged; {new} new TTF glyphs; {len(missing)} fallback glyphs; total {n}.')
    return result,missing


def main():
    ap=argparse.ArgumentParser(description=__doc__)
    ap.add_argument('erf',type=Path);ap.add_argument('gfx',type=Path);ap.add_argument('ttf',type=Path)
    ap.add_argument('--out',type=Path,default=Path('hybrid_output'))
    args=ap.parse_args()
    version,head,tags=unpack_gfx(extract(args.erf.read_bytes()))
    _,_,oldtags=unpack_gfx(args.gfx.read_bytes())
    old={S.unpack_from('<H',x)[0]:x for t,x in oldtags if t==48}
    tt=TTFont(args.ttf);require('glyf' in tt,'TTF must contain TrueType outlines')
    cache={};out=[];fallback=set();ids=[]
    for t,x in tags:
        if t==75:
            id,=S.unpack_from('<H',x);ids.append(id)
            x,missing=build_font(x,old[id],tt,cache);fallback.update(missing)
        out.append((t,x))
    require(ids==[1,3],'Unexpected original font IDs')
    final=pack_gfx(version,head,out)
    require(unpack_gfx(final)==(version,head,out),'GFX round-trip mismatch')
    target=args.out/'fonts_en-us.gfx';require(target.resolve()!=args.gfx.resolve(),'Refusing to overwrite input')
    require(not target.exists(),'Output already exists; choose a different --out folder')
    args.out.mkdir(parents=True,exist_ok=True);target.write_bytes(final)
    (args.out/'fallback_characters.txt').write_text('\n'.join(f'U+{c:04X} {chr(c)}' for c in sorted(fallback)),encoding='utf-8')
    print(f'Output: {target.resolve()} ({len(final):,} bytes). Game testing still required.')

if __name__=='__main__':main()
