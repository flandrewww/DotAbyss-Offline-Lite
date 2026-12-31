"""Installed backend. Everything mutable belongs to a marked, private Lite installation."""
from pathlib import Path
import importlib
import ctypes
import hashlib
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
import urllib.request
import uuid
import zipfile

APP=Path(__file__).resolve().parent
HOME=APP.parents[1]
LIB=HOME/'Library'
CLIENT=HOME/'Client'
BEP=CLIENT/'BepInEx'
LOCAL=LIB/'Local'
STATE=HOME/'installation.json'
OWN=HOME/'.lite2-owner'
STAMP=b'DotAbyssLite2/preview-1'
sys.path[:0]=[str(APP),str(APP.parent/'Runtime/Lib/site-packages'),str(LIB/'Data/Source'),
              str(LIB/'Data/Source/tools/client-mod')]
from prepare import GAME,DATA,sha,check,safe,put,load,save,compile_local,indexes,story_index,read_master

PROFILE=Path.home()/'AppData/LocalLow/EXNOA LLC_'/GAME
PRIVATE=PROFILE.parents[1]/'Lite2Tests'/GAME
VERSION=load(APP/'profile.json')
PIN=load(APP/'inputs.json')
LEDGER=HOME/'files.json'
ACTIVE=HOME/'session.json'
FLAG=BEP/'lite-session.txt'
CFG=BEP/'config'
ARCHIVES=PIN['archives']
MODES=VERSION['modes']
MASTER=LOCAL/'master.dat'
CATALOG=LOCAL/'catalog.bin'
PAIR=LOCAL/'catalog.bin.hash'
CATALOGS=[*VERSION['catalogVariants'],VERSION['catalog']]
REPAIR='安装未完成或记录损坏，请退出管理器，用 Beta 1.2 安装器选择原位置更新或修复。存档会保留。'


def note(s):
    print(s,flush=True)


def check_owner():
    check(safe(OWN).read_bytes()==STAMP and HOME.name.lower()=='dotabysslite2','安装目录标识错误')
    safe(HOME)
    for p in (APP,LIB,CLIENT,BEP,CFG,LOCAL,STATE,ACTIVE,LEDGER):
        safe(p)


def member(name):
    check(isinstance(name,str) and len(name)<245 and not re.search(r'[:\\*?"<>|\x00-\x1f]',name)
          and all(x not in ('','.','..') and not x.endswith((' ','.')) and not Path(x).is_reserved()
                  for x in name.split('/')),'组件路径无效')
    return name


def dest(rel):
    check(rel.startswith(('Library/','Client/')),'非安装文件')
    return safe(HOME/member(rel))


def inventory():
    if not LEDGER.is_file():
        return {}
    try:
        files=load(LEDGER)
        check(isinstance(files,dict) and all(isinstance(v,str) and re.fullmatch('[0-9a-f]{64}',v)
                                              for v in files.values()),REPAIR)
        return files
    except ValueError as e:
        raise ValueError('安装文件清单损坏，已保留存档和现有文件。请使用安装器修复。') from e


def record(paths):
    items=inventory()
    for p in paths:
        name=p.relative_to(HOME).as_posix()
        check(dest(name)==p,'安装路径错误')
        check(not name.startswith('Client/BepInEx/config/'),'不可登记用户存档')
        items[name]=sha(p)
    save(LEDGER,items)


def check_source(game):
    check(game.is_absolute() and game.is_dir() and game.resolve()==game and
          not HOME.is_relative_to(game) and not game.is_relative_to(HOME),'游戏目录和安装目录必须分开，不能使用目录链接')
    for name,digest in PIN['body'].items():
        src=game/name
        check(src.is_file(),'正式游戏缺少文件，请核对游戏目录或用官方客户端修复 '+name)
        check(src.resolve()==src,'正式游戏文件不支持链接 '+name)
        check(sha(src)==digest,'正式游戏文件内容不同，仅支持 X 版 1.21.0，请检查版本和替换过的文件 '+name)
    cache=game/DATA/'Caches'
    check(cache.is_dir() and cache.resolve()==cache,'缺少资源，请先在正式版完成一键下载')
    cfg=PROFILE/'AbsfRuntimeConfig.dat'
    check(cfg.is_file() and sha(cfg)==PIN['config'],'缺少已适配的启动配置，请先正常启动正式版')
    return cache


def catalog_ready(cache,spec):
    # These four bundles differ across the two 1.21.0 catalogs.
    for rel in spec['probes']:
        path=cache/rel/'__data'
        if not path.is_file() or path.resolve()!=path:
            return False
        with path.open('rb') as f:
            if f.read(8)!=b'UnityFS\x00':
                return False
    return True


def choose_catalog(folder,cache):
    bins=sorted((p for p in folder.glob('*.bin') if p.is_file() and p.resolve()==p),
                key=lambda p:p.stat().st_mtime_ns,reverse=True)
    check(bins,'未找到资源清单。请使用启动正式游戏的 Windows 用户运行安装器，并确认已进入游戏。')
    missing_pair=missing_data=None
    # Prefer a verified revision with its own assets, regardless of cache filenames or timestamps.
    for spec in CATALOGS:
        for p in bins:
            if p.stat().st_size!=spec['size'] or sha(p)!=spec['bin']:
                continue
            pair=next((f for f in (p.with_suffix('.bin.hash'),p.with_suffix('.hash'))
                       if f.is_file() and f.resolve()==f and f.stat().st_size==32 and sha(f)==spec['pair']),None)
            if pair is None:
                missing_pair=p.name
                continue
            if not catalog_ready(cache,spec):
                missing_data=p.name
                break
            note('已匹配资源清单 '+p.name+' 和 '+pair.name)
            return p,pair,spec
    if missing_data:
        raise ValueError('清单已识别，但所选游戏目录缺少对应资源。请确认一键下载使用的是该目录。'+missing_data)
    if missing_pair:
        raise ValueError('已识别资源清单，但同名 .hash 缺失或不匹配。请启动正式游戏后正常退出，再重试。'+missing_pair)
    p=bins[0]
    raise ValueError('当前资源清单未适配，请反馈此截图，无需反复下载。'
                     +p.name+'，'+str(p.stat().st_size)+' 字节，SHA-256 '+sha(p)[:16])


def choose_master(folder):
    check(folder.is_dir() and folder.resolve()==folder,'未找到正式版下载缓存，请先登录正式游戏并完成一键下载')
    candidates=sorted((p for p in folder.glob('*.dat') if re.fullmatch('[0-9a-f]{32}[.]dat',p.name)
                       and p.is_file() and p.resolve()==p and not p.is_symlink()),
                      key=lambda p:(p.stat().st_mtime_ns,p.name),reverse=True)
    check(candidates,'未找到完整主表，请先登录正式游戏并完成一键下载')
    reason=''
    for p in candidates:
        try:
            check(12*1024**2<=p.stat().st_size<=24*1024**2,'主表大小异常')
            data=p.read_bytes()
            h=hashlib.sha256(data).hexdigest()
            if p.name in VERSION['masters']:
                check(h==VERSION['masters'][p.name],'已知主表的校验值不符')
            else:
                read_master(data,PIN['shapes'])
            note('正在核对本机主表 '+p.name)
            return p,h
        except (OSError,ValueError) as e:
            reason=reason or str(e)
            note('跳过不匹配的主表 '+p.name)
    raise ValueError('没有兼容的 1.21.0 主表。'+reason+'。请完成正式版下载或等待适配。')


def scan(game):
    cache=check_source(game)
    catalog=choose_catalog(PROFILE/'com.unity.addressables',cache)
    master,h=choose_master(PROFILE/'DownloadCache')
    return catalog,master,h


def installed_state():
    try:
        obj=load(STATE)
        check(isinstance(obj,dict) and obj.get('build')==PIN['build'] and
              isinstance(obj.get('source'),str) and isinstance(obj.get('compiled'),bool)
              and isinstance(obj.get('masterHash'),str) and sha(LEDGER)==obj.get('inventory'),REPAIR)
        return obj
    except (OSError,ValueError,TypeError) as e:
        raise ValueError(REPAIR) from e


def launch_inputs():
    obj=installed_state()
    game=Path(obj['source'])
    cache=check_source(game)
    spec=next((s for s in CATALOGS if s['bin']==obj.get('catalogHash')),None)
    check(spec and safe(CATALOG).is_file() and safe(PAIR).is_file() and
          sha(CATALOG)==spec['bin'] and sha(PAIR)==spec['pair'],'离线资源清单损坏，请用安装器在原位置修复')
    check(catalog_ready(cache,spec),'正式版已更换资源或缺少对应文件，请用安装器在原位置更新')
    # The official DownloadCache is transient. Never pair new data with old DLLs.
    check(safe(MASTER).is_file() and sha(MASTER)==obj['masterHash']==inventory().get('Library/Local/master.dat'),
          '离线主表缺失或损坏，请用安装器在原位置修复')
    return obj,game,CATALOG,MASTER


def fetch(name,near,tmp):
    url,digest=ARCHIVES[name]
    for path in (near/name,HOME/'Packages'/name):
        if path.is_file():
            check(sha(path)==digest,'离线依赖校验失败，请移除或重新下载 '+name)
            return path
    note('正在下载并校验 '+name)
    target=tmp/name
    for i in range(3):
        try:
            req=urllib.request.Request(url,headers={'User-Agent':'DotAbyssLite/2.0 (Windows x64; local installer)'})
            with urllib.request.urlopen(req,timeout=60) as r,target.open('wb') as f:
                check(r.url.startswith('https://'),'下载连接异常')
                total=0
                while chunk:=r.read(512*1024):
                    total+=len(chunk)
                    check(total<=80*1024**2,'下载文件过大')
                    f.write(chunk)
            check(sha(target)==digest,'下载校验失败 '+name)
            return target
        except (OSError,ValueError) as e:
            if i==2:
                raise ValueError('获取 '+name+' 失败。请检查网络，或将原始依赖包放在安装器旁重试。') from e
            time.sleep(1)


def files_from(archives):
    with zipfile.ZipFile(archives['bep.zip']) as z:
        for name in z.namelist():
            if name.endswith('/'):
                continue
            if name.startswith(('dotnet/','BepInEx/core/')):
                yield 'Client/'+member(name),z.read(name)
            elif name in ('doorstop_config.ini','winhttp.dll'):
                yield 'Library/Boot/'+name,z.read(name)
    yield 'Client/BepInEx/unity-libs/6000.3.8.zip',archives['6000.3.8.zip'].read_bytes()
    with zipfile.ZipFile(archives['compiler.zip']) as z:
        for name in z.namelist():
            if name.startswith('tasks/net472/') and not name.endswith('/'):
                yield 'Library/Compiler/'+member(name[len('tasks/net472/'):]),z.read(name)
    with zipfile.ZipFile(archives['source.zip']) as z:
        for rel,original in PIN['readers'].items():
            yield 'Library/Data/Source/'+member(rel),z.read(original)
        for name,row in load(APP/'modules.json').items():
            base=z.read(row['original']).decode('utf-8-sig').replace('\r\n','\n').splitlines(True) if row['original'] else []
            for start,stop,lines in reversed(row['changes']):
                base[start:stop]=[lines]
            data=''.join(base).encode()
            check(hashlib.sha256(data).hexdigest()==row['sha'],'模块源文件校验失败 '+name)
            yield 'Library/Sources/'+member(name),data


def private_body(game):
    for name,h in PIN['body'].items():
        data=(game/name).read_bytes()
        check(hashlib.sha256(data).hexdigest()==h,'正式版文件在准备期间发生变化')
        if name in (DATA+'/app.info',DATA+'/globalgamemanagers'):
            a,b=(1264,2212) if name.endswith('globalgamemanagers') else (0,len(data))
            check(data[a:b].count(b'EXNOA LLC.')==1,'无法创建独立设置目录')
            data=data[:a]+data[a:b].replace(b'EXNOA LLC.',b'Lite2Tests')+data[b:]
        yield 'Client/'+name,data


def check_private():
    for name,h in PIN['private'].items():
        check(sha(safe(CLIENT/name))==h,'离线本体不匹配，请修复')
    src=PROFILE/'AbsfRuntimeConfig.dat'
    cfg=safe(PRIVATE/'AbsfRuntimeConfig.dat')
    check(sha(src)==PIN['config'],'启动配置不匹配')
    if not cfg.exists():
        put(cfg,src.read_bytes())
    check(sha(cfg)==PIN['config'],'独立配置发生变化，请检查 Lite2Tests')


def audit():
    inv=inventory()
    check(inv,'缺少文件清单，请修复')
    for name,h in inv.items():
        f=dest(name)
        if not f.is_file() or sha(f)!=h:
            return name
    return None


def install(game,near):
    (cat,pair,spec),master,fingerprint=scan(game)
    try:
        saved=load(STATE) if STATE.exists() else {}
        if not isinstance(saved,dict):
            saved={}
    except ValueError:
        saved={}
    tracked=LEDGER.exists() and sha(LEDGER)==saved.get('inventory')
    current=(tracked and saved.get('build')==PIN['build'] and isinstance(saved.get('compiled'),bool)
             and isinstance(saved.get('counts'),dict) and saved['counts'].get('stories')==1660)
    same_catalog=(current and saved.get('catalogHash')==spec['bin'] and CATALOG.is_file() and PAIR.is_file())
    same=(same_catalog and saved.get('masterHash')==fingerprint and saved.get('source')==str(game)
          and MASTER.is_file() and inventory().get('Library/Local/master.dat')==fingerprint)
    reuse=current and not audit()
    if same and reuse:
        note('文件核对通过，无需重复安装。')
        return
    check(shutil.disk_usage(HOME).free>=2300*1024**2,'请先腾出 2.3 GiB 可用空间')
    LIB.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=LIB,prefix='Prepare-') as td:
        tmp=Path(td)
        inv=inventory()
        files=tmp/'local'
        snapshot=files/'master.dat'
        put(snapshot,master.read_bytes())
        check(sha(snapshot)==fingerprint,'下载期间主表发生变化，请退出正式游戏并重试')
        local_cat=files/CATALOG.name
        put(local_cat,cat.read_bytes())
        put(files/PAIR.name,pair.read_bytes())
        check(sha(local_cat)==spec['bin'] and sha(files/PAIR.name)==spec['pair'],
              '准备期间资源清单发生变化，请退出正式游戏并重试')
        # Same-version data refresh reuses the already verified tools and compiler.
        archives={} if reuse else {n:fetch(n,near,tmp) for n in ARCHIVES}
        note('正在准备运行库和本机生成工具…')
        changed=[]
        def store(rel,data):
            p=dest(rel)
            if p.exists() and rel not in inv:
                check(sha(p)==hashlib.sha256(data).hexdigest(),'保留未知文件 '+rel)
            put(p,data)
            changed.append(p)
        def flush():
            if changed:
                record(changed)
                changed.clear()
        try:
            if not reuse:
                for item in files_from(archives):
                    store(*item)
            flush()
            importlib.invalidate_caches()
            story={n:h for n,h in inv.items() if n.startswith('Library/Local/Stories/')}
            try:
                counts=indexes(game,local_cat,snapshot,files,tmp)
            except (KeyError,IndexError,TypeError,AssertionError,StopIteration,ValueError) as e:
                raise ValueError('主表或资源不兼容，请完成一键下载或等待适配。'+str(e)[:160]) from e
            unchanged=(same_catalog and saved.get('source')==str(game) and
                       counts['storyHash']==saved['counts'].get('storyHash'))
            if unchanged and len(story)>=1661 and all(dest(n).is_file() and sha(dest(n))==h for n,h in story.items()):
                counts['stories']=saved['counts']['stories']
                note('剧情索引完好，复用本机预览。')
            else:
                try:
                    counts['stories']=story_index(game,local_cat,snapshot,files/'Stories',tmp)
                except (KeyError,IndexError,TypeError,AssertionError,StopIteration,ValueError) as e:
                    raise ValueError('剧情资源不匹配，请先完成正式版一键下载。'+str(e)[:150]) from e
            note('正在准备独立运行文件，不复制游戏缓存…')
            if not reuse:
                for item in private_body(game):
                    store(*item)
            for p in files.rglob('*'):
                if p.is_file():
                    store('Library/Local/'+p.relative_to(files).as_posix(),p.read_bytes())
            flush()
            compile_local(LIB,CLIENT,LIB/'Boot',initial=True)
            record([LIB/'Boot/FirstBuild.dll'])
        finally:
            flush()
        check_private()
        # Rebuild on next startup. Stale interop must not block its own regeneration.
        inv=inventory()
        for name in list(inv):
            if name.startswith(('Library/Modules/','Client/BepInEx/interop/','Client/BepInEx/unity-libs/')) and not name.endswith('6000.3.8.zip'):
                p=dest(name)
                if name.startswith('Library/Modules/'):
                    if p.is_file() and sha(p)!=inv[name]:
                        p.unlink()
                    if not p.exists():
                        inv.pop(name)
                    continue
                if p.is_file() and sha(p)!=inv[name]:
                    raise ValueError('保留已变化的本机生成文件，请移出后重试 '+name)
                if not p.exists():
                    inv.pop(name)
        save(LEDGER,inv)
        save(STATE,dict(build=PIN['build'],source=str(game),master=master.name,masterHash=fingerprint,
                        catalog=str(CATALOG),catalogHash=spec['bin'],
                        counts=counts,inventory=sha(LEDGER),compiled=False))
        note('安装完成，第一次启动会在本机生成代理和插件。')


def plugin_names(mode):
    return [name for name in MODES[mode]['plugins']]


def plugin_paths(mode):
    for name in plugin_names(mode):
        yield LIB/'Modules'/mode.title()/(name+'.dll'),BEP/'plugins'/name/(name+'.dll')


def deploy(mode):
    inv=inventory()
    for source,target in plugin_paths(mode):
        check(sha(source)==inv[source.relative_to(HOME).as_posix()],'插件文件变动，请修复')
        stage(target,source.read_bytes())


def compile_all():
    note('正在本机编译三个模式的插件…')
    out=LIB/'Modules'
    compile_local(LIB,CLIENT,out)
    paths=[p for mode in MODES for p,_ in plugin_paths(mode)]
    for folder in ['interop','unity-libs']:
        paths.extend(p for p in (BEP/folder).rglob('*') if p.is_file() and p.suffix in ('.dll','.txt','.zip'))
    record(paths)
    obj=load(STATE)
    obj.update(compiled=True,inventory=sha(LEDGER))
    save(STATE,obj)


def compile_first():
    marker=load(ACTIVE)
    check(marker['id']==os.environ.get('DOTABYSS_LITE_SESSION') and
          FLAG.read_text()==marker['mode']+':'+marker['id'],'缺少管理器标志')
    compile_all()
    deploy(marker['mode'])


def stage(path,data):
    path=safe(path)
    check(not path.exists(),'有其他加载器或未结束的会话 '+path.name)
    meta=load(ACTIVE)
    meta['files'][path.relative_to(HOME).as_posix()]=hashlib.sha256(data).hexdigest()
    save(ACTIVE,meta)
    path.parent.mkdir(exist_ok=True,parents=True)
    with path.open('xb') as f:
        f.write(data)


def recover():
    if not ACTIVE.exists():
        return
    meta=load(ACTIVE)
    allowed={CLIENT/'winhttp.dll',CLIENT/'doorstop_config.ini',FLAG,BEP/'patchers/FirstBuild.dll'}
    allowed.update(target for _,target in plugin_paths(meta['mode']))
    for rel,h in reversed(list(meta['files'].items())):
        p=dest(rel)
        check(p in allowed,'会话路径异常')
        if p.exists():
            check(sha(p)==h,'会话文件已经被修改，保留 '+p.name)
            p.unlink()
    ACTIVE.unlink()


def launch(mode):
    obj,game,cat,master=launch_inputs()
    check_private()
    check(not audit(),'文件不完整，请修复')
    for sub in ('plugins','patchers','config'):
        folder=safe(BEP/sub)
        for f in folder.rglob('*'):
            safe(f)
            if sub!='config':
                check(f.suffix.lower()!='.dll','存在未登记的插件，请核对 '+f.name)
    for p in [CLIENT/'winhttp.dll',CLIENT/'doorstop_config.ini',FLAG]:
        check(not p.exists(),'发现其他加载器或会话残留，请核查 '+p.name)
    uid=uuid.uuid4().hex
    env={k:v for k,v in os.environ.items() if not k.upper().startswith(('DOORSTOP_','DOTABYSS_','LITE2_'))}
    env.update(DOTABYSS_LITE_SESSION=uid,DOTABYSS_LITE_STORY=str(LOCAL/'Stories'),
               DOTABYSS_MASTER_DAT=str(master),DOTABYSS_LITE_CATALOG=str(cat),
               DOTABYSS_LITE_READ_ROOT=str(game),DOTABYSS_LITE_READ_DATA=str(game/DATA))
    if mode=='gacha':
        trial=safe(BEP/'trial'/uid)
        trial.mkdir(parents=True)
        env.update(DOTABYSS_GACHA_TRIAL='play-'+uid,DOTABYSS_GACHA_ONLY=str(CLIENT),
                   DOTABYSS_LITE_ART=str(LOCAL/'Art'))
        for f in [LOCAL/('dotabyss.gacha.'+n+'.json') for n in ('video-pools','r18-assets','ui-resource-map')]:
            put(CFG/f.name,f.read_bytes())
        put(BEP/'LocalData/practice-version.json',(LOCAL/'practice-version.json').read_bytes())
    else:
        defaults=(APP/'defaults.ini').read_text(encoding='utf8').replace('CatalogFile = catalog_1.bin','CatalogFile = '+str(cat))
        put(CFG/'dotabyss.storyviewer.cfg',defaults.encode())
        if mode=='battle':
            env.update(DOTABYSS_BATTLE_PRACTICE='1',DOTABYSS_BATTLE_NO_AUTO='1')
    fresh=not obj['compiled']
    config=('[IL2CPP]\nUpdateInteropAssemblies = '+str(fresh).lower()+
            '\nUnityBaseLibrariesSource = 6000.3.8.zip\n[Logging.Console]\nEnabled = false\n[Logging.Disk]\nInstantFlushing = true\n')
    put(CFG/'BepInEx.cfg',config.encode())
    save(ACTIVE,dict(mode=mode,id=uid,files={}))
    try:
        stage(FLAG,(mode+':'+uid).encode())
        if fresh:
            stage(BEP/'patchers/FirstBuild.dll',(LIB/'Boot/FirstBuild.dll').read_bytes())
            note('首次初始化，可能需要数分钟，请等待游戏窗口出现…')
        else:
            deploy(mode)
            note('正在启动，退出游戏后可以切换模式。')
        for name in ['doorstop_config.ini','winhttp.dll']:
            stage(CLIENT/name,(LIB/'Boot'/name).read_bytes())
        log=BEP/'LogOutput.log'
        safe(log)
        if log.exists():
            log.unlink()
        child=subprocess.Popen([CLIENT/(GAME+'.exe'),'-logFile',safe(BEP/'LitePlayer.log')],cwd=CLIENT,env=env)
        while True:
            try:
                code=child.wait()
                break
            except KeyboardInterrupt:
                pass
        check(code==0 and log.exists() and load(STATE)['compiled'],'启动或初始化失败，请检查安装并修复')
        text=log.read_text(encoding='utf-8-sig',errors='replace')
        actual=re.findall(r'Loading \[([^\]]+)\]',text)
        expected=[('DotAbyss Gacha Simulator' if n=='GachaSimulator' else n)+' '+v for n,v in MODES[mode]['plugins'].items()]
        check(sorted(actual)==sorted(expected),'模块未正确加载，请修复')
        note('游戏已退出，模式可以切换。')
    finally:
        recover()
        if mode=='gacha':
            for name in ('ready.txt','result.txt','trace.log'):
                safe(trial/name).unlink(missing_ok=True)
            if not any(trial.iterdir()):
                trial.rmdir()


def uninstall():
    paths=inventory()
    kept=0
    dirs=set()
    for rel,h in paths.items():
        p=dest(rel)
        if p.is_file():
            if rel.startswith('Client/BepInEx/config/') or sha(p)!=h:
                kept+=1
                continue
            p.unlink()
        dirs.update(d for d in p.parents if d.is_relative_to(HOME) and d!=HOME)
    for d in sorted(dirs,key=lambda f:-len(f.parts)):
        if d.is_dir() and not any(d.iterdir()):
            d.rmdir()
    for p in (STATE,LEDGER):
        p.unlink(missing_ok=True)
    note('卸载完成，保留本机存档、日志、配置及改动过的文件。')


def main(args):
    check_owner()
    if args==['compile']:
        compile_first()
        return
    kernel=ctypes.WinDLL('kernel32',use_last_error=True)
    kernel.CreateMutexW.restype=ctypes.c_void_p
    handle=kernel.CreateMutexW(None,True,r'Local\DotAbyssGacha.Launcher')
    check(handle and ctypes.get_last_error()!=183,'管理器正在运行其他任务')
    tool=Path(os.environ['SystemRoot'])/'System32/tasklist.exe'
    tasks=subprocess.check_output([tool,'/FI','IMAGENAME eq '+GAME+'.exe','/FO','CSV','/NH'],
                                  creationflags=subprocess.CREATE_NO_WINDOW)
    check(not tasks.lstrip().startswith(b'"'),'请先退出游戏再继续')
    recover()
    if len(args)==3 and args[0]=='install':
        install(Path(args[1]),Path(args[2]))
    elif args==['remove']:
        uninstall()
    elif len(args)==1 and args[0] in MODES:
        launch(args[0])
    else:
        raise ValueError('启动参数错误')


if __name__=='__main__':
    try:
        main(sys.argv[1:])
    except Exception as e:
        msg=(str(e) or type(e).__name__).replace('\n',' ')[:600]
        if sys.argv[1:]==['compile']:
            put(HOME/'local-build.log',msg.encode())
        note('未完成　'+msg)
        sys.exit(1)
