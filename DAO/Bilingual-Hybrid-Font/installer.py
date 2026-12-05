#!/usr/bin/env python3
"""Local install/uninstall of the DAO hybrid font. No game executable changes."""
import argparse, ctypes, hashlib, json, os, re, shutil, subprocess, sys, tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
ORIGINAL = '212b70d81a6f7e5b6020e65a1f1334158a88a02dbf6c8b39f06004aeea26d249'
READY = '56adcf89b3f7bfc9175d24068aaa10ffbd9a908ddcbfddff93da52b3ccd160d3'
REQUIRED = ['Language/core_en-us.tlk','Language/singleplayer_en-us.tlk','Language/core_ep1_en-us.tlk','Language/dao_prc_ep_1_en-us.tlk','Language/fonts_en-us.gfx']
FONT = 'Language/fonts_en-us.gfx'

def sha(p):
    with p.open('rb') as f: return hashlib.file_digest(f,'sha256').hexdigest()

def ensure(ok,msg):
    if not ok: raise RuntimeError(msg)

def documents():
    if os.name == 'nt':
        buf=ctypes.create_unicode_buffer(32768)
        if ctypes.windll.shell32.SHGetFolderPathW(None,5,None,0,buf)==0: return Path(buf.value)
    return Path.home()/'Documents'

def choose(prompt,check):
    while True:
        s=input(prompt+'\n> ').strip().strip('"')
        if not s: raise RuntimeError('Cancelled / 已取消')
        p=Path(s).expanduser().resolve()
        if check(p): return p
        print('Invalid path; try again / 路径不正确，请重试')

def find_game():
    roots=[]
    if os.name=='nt':
        import winreg
        for hive,key,name in [(winreg.HKEY_CURRENT_USER,r'Software\Valve\Steam','SteamPath'),(winreg.HKEY_LOCAL_MACHINE,r'SOFTWARE\WOW6432Node\Valve\Steam','InstallPath'),(winreg.HKEY_LOCAL_MACHINE,r'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 47810','InstallLocation')]:
            try:
                with winreg.OpenKey(hive,key) as k: roots.append(Path(winreg.QueryValueEx(k,name)[0]))
            except OSError: pass
    if os.environ.get('ProgramFiles(x86)'): roots.append(Path(os.environ['ProgramFiles(x86)'])/'Steam')
    check=lambda p: (p/'packages/core/data/guiexport.erf').is_file() and (p/'bin_ship/DAOrigins.exe').is_file()
    for r in list(roots):
        v=r/'steamapps/libraryfolders.vdf'
        if v.is_file():
            for s in re.findall(r'"path"\s*"([^"\n]+)"',v.read_text(encoding='utf-8-sig',errors='replace')): roots.append(Path(s.replace('\\\\','\\')))
    for r in roots:
        for p in (r,r/'steamapps/common/Dragon Age Ultimate Edition',r/'steamapps/common/Dragon Age Origins'):
            if check(p): return p
    return choose('Paste the game folder containing bin_ship and packages / 粘贴包含 bin_ship 和 packages 的游戏目录（Steam：浏览本地文件）',check)

def valid_patch(p):
    return p.is_dir() and all((p/x).is_file() for x in REQUIRED) and (p/'DLC').is_dir() and any((p/'DLC').glob('*.tlk'))

def find_patch(dest):
    if dest.exists():
        ensure(valid_patch(dest),'Existing 3DM folder is incomplete. Back it up outside override and fix the patch first. / 已安装的 3DM 不完整，请先备份并修复。')
        return dest
    candidates=[HERE/'3DM',HERE/'3DMv3_ChineseSimplified_English_1.2'/'3DM']
    for p in candidates:
        if valid_patch(p): return p
    return choose('Paste extracted 3DM folder path / 粘贴已解压的 3DM 文件夹路径（包含 Language 和 DLC）',valid_patch)

def files(root):
    return {p.relative_to(root).as_posix():sha(p) for p in root.rglob('*') if p.is_file()}

def replace(src,dest):
    fd,name=tempfile.mkstemp(prefix='.dao-font-',suffix='.tmp',dir=dest.parent); os.close(fd)
    try:
        shutil.copyfile(src,name); os.replace(name,dest)
    finally: Path(name).unlink(missing_ok=True)

def check_conflicts(override,dest,source):
    if not override.exists(): return
    names={Path(x).name.lower() for x in REQUIRED} | {p.name.lower() for p in (source/'DLC').glob('*.tlk')}
    conflicts=[p for p in override.rglob('*') if p.is_file() and p.name.lower() in names and not p.is_relative_to(dest)]
    if conflicts: raise RuntimeError('Competing localization files / 检测到其他汉化文件，请先移出 override:\n'+'\n'.join(str(p) for p in conflicts))

def running():
    if os.name=='nt':
        r=subprocess.run(['tasklist','/FI','IMAGENAME eq DAOrigins.exe','/FO','CSV','/NH'],capture_output=True,check=True)
        return b'daorigins.exe' in r.stdout.lower()
    return False

def install(args,root):
    override=root/'packages/core/override'; dest=override/'3DM'; state=root/'DAO_Hybrid_Font_Backup'
    ensure(not state.exists(),'Backup already exists. Uninstall first / 已存在安装备份，请先卸载。')
    ensure(root.is_dir(),'Launch DAO once first / 请先运行一次游戏。')
    source=(args.patch.resolve() if args.patch else find_patch(dest)) if not dest.exists() else find_patch(dest)
    ensure(valid_patch(source),'Invalid 3DM patch / 双语补丁结构不完整')
    check_conflicts(override,dest,source)
    old=source/FONT; old_hash=sha(old)
    if dest.exists() and old_hash==READY:
        print('Already installed / 已经是实测混合字体。No changes; no installer backup exists / 本次未修改，也未建立卸载备份。'); return
    ensure(old_hash==ORIGINAL,'This is not the reference unmodified 3DM v1.2 font. Use the original patch; if already hybrid, no reinstall needed. / 不是已验证的原始 3DM v1.2 字体；请使用原补丁，若已安装混合字体则无需重装。')
    payload=args.payload or next((p for p in [HERE/'payload/fonts_en-us.gfx',HERE/'fonts_en-us.gfx'] if p.is_file() and sha(p)==READY),None)
    print('Target / 安装位置:',dest)
    print('Mode / 模式:', 'font only / 仅替换字体' if dest.exists() else 'bilingual patch + font / 安装双语补丁和字体')
    if not args.yes: ensure(input('Continue? [Y/N] / 确认安装？ ').strip().lower()=='y','Cancelled / 已取消')
    with tempfile.TemporaryDirectory(prefix='DAO-Hybrid-') as td:
        temp=Path(td)
        if payload:
            ensure(payload.is_file() and sha(payload)==READY,'Ready GFX hash does not match / 成品字体校验失败')
            generated=payload
        else:
            game=args.game_root or find_game(); erf=game/'packages/core/data/guiexport.erf'
            ensure(erf.is_file(),'Missing guiexport.erf / 游戏资源缺失')
            font=args.font or HERE/'LXGWWenKai-Medium.ttf'
            if not font.is_file(): font=choose('Paste LXGWWenKai-Medium.ttf path / 粘贴霞鹜文楷 Medium TTF 文件路径',lambda p:p.is_file() and p.name.lower()=='lxgwwenkai-medium.ttf')
            subprocess.run([sys.executable,str(HERE/'dao_hybrid_font_builder.py'),str(erf),str(old),str(font),'--out',str(temp/'built')],check=True)
            generated=temp/'built/fonts_en-us.gfx'
        new_hash=sha(generated)
        ensure(new_hash!=old_hash,'Generated font unchanged / 字体未改变')
        mode='existing' if dest.exists() else 'fresh'
        # Save a recovery record before touching the destination, outside override.
        state.mkdir(); shutil.copyfile(old,state/'original.gfx')
        record={'mode':mode,'old_sha256':old_hash,'new_sha256':new_hash,'files':{}}
        try:
            if mode=='fresh':
                stage=state/'staged'; (stage/'Language').mkdir(parents=True); (stage/'DLC').mkdir()
                for sub in ('Language','DLC'):
                    for p in (source/sub).glob('*.tlk'): shutil.copyfile(p,stage/sub/p.name)
                shutil.copyfile(generated,stage/FONT); record['files']=files(stage)
                (state/'state.json').write_text(json.dumps(record,indent=2),encoding='utf-8')
                override.mkdir(parents=True,exist_ok=True); ensure(not dest.exists(),'3DM appeared during installation / 目标已存在')
                os.rename(stage,dest)
            else:
                (state/'state.json').write_text(json.dumps(record,indent=2),encoding='utf-8')
                ensure(sha(dest/FONT)==old_hash,'Font changed during installation / 字体在安装中发生变化')
                replace(generated,dest/FONT)
        except Exception:
            # Keep recovery data if a write fails; do not silently delete it.
            print('Recovery data / 恢复资料:',state); raise
    print('Installed / 安装完成. Launch in English/en-us / 请以英文语言启动游戏。')

def uninstall(args,root):
    dest=root/'packages/core/override/3DM'; state=root/'DAO_Hybrid_Font_Backup'; rec=state/'state.json'
    ensure(rec.is_file(),'No installation record / 未找到本安装器的备份记录')
    r=json.loads(rec.read_text(encoding='utf-8')); original=state/'original.gfx'
    ensure(original.is_file() and sha(original)==r['old_sha256'],'Backup verification failed / 备份校验失败')
    ensure((dest/FONT).is_file(),'Installed font missing / 已安装字体不存在')
    ensure(sha(dest/FONT)==r['new_sha256'],'Font changed since installation; refusing overwrite. / 字体已被修改，拒绝覆盖。')
    if r['mode']=='fresh': ensure(files(dest)==r['files'],'3DM folder has changed. Uninstall manually using backup; no files removed. / 3DM 目录已改变，请手动卸载；未删除文件。')
    if not args.yes: ensure(input('Restore previous state? [Y/N] / 确认恢复？ ').strip().lower()=='y','Cancelled / 已取消')
    if r['mode']=='existing': replace(original,dest/FONT)
    elif r['mode']=='fresh': os.rename(dest,state/'removed_3DM')
    else: raise RuntimeError('Unknown install mode')
    # Archive recovery record instead of deleting user data.
    archive=Path(tempfile.mkdtemp(prefix='DAO_Hybrid_Font_Restored_',dir=root)); os.rename(state,archive/'backup')
    print('Restored / 已恢复. Backup archive / 备份存档:',archive)

def main():
    ap=argparse.ArgumentParser(); ap.add_argument('action',choices=['install','uninstall']); ap.add_argument('--documents',type=Path); ap.add_argument('--game-root',type=Path); ap.add_argument('--patch',type=Path); ap.add_argument('--font',type=Path); ap.add_argument('--payload',type=Path); ap.add_argument('--yes',action='store_true'); a=ap.parse_args()
    ensure(not running(),'Close DAO first / 请先关闭游戏')
    root=(a.documents or documents())/'BioWare/Dragon Age'
    (install if a.action=='install' else uninstall)(a,root)

if __name__=='__main__':
    try: main()
    except (Exception,KeyboardInterrupt) as e:
        print('ERROR / 错误:',e,file=sys.stderr); sys.exit(1)
