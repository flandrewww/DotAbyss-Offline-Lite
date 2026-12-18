from pathlib import Path
import sys,os,json,shutil,subprocess,hashlib,tempfile,zipfile,msvcrt,contextlib,traceback,urllib.request,time
app=Path(__file__).resolve().parent;home=app.parent;data=home/'Data';client=home/'Client';state=home/'state.json';viewer=Path('BepInEx/plugins/StoryViewer');game='ドットアビスX.exe';folder='ドットアビスX_Data';user=Path.home()/'AppData/LocalLow/EXNOA LLC_/ドットアビスX'
sys.path[:0]=[str(app),str(home/'Runtime/Lib/site-packages')]
packages={
 'source.zip':('https://codeload.github.com/Luo-Lio/dotabyss/zip/refs/tags/20261012','1a3e9788ecbb2c3797b6d3eb284e0c92b3bd1800d8883e694c01a119e6f5c3a4'),
 'bep.zip':('https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip','5b63d7d0e92a2448ccd13b738ff95ff1cc1026c6d718555d4df8e6c824953ac4'),
 'compiler.zip':('https://api.nuget.org/v3-flatcontainer/microsoft.net.compilers.toolset/4.8.0/microsoft.net.compilers.toolset.4.8.0.nupkg','37333f4f1e2ce55e621355d6da651dc23d4cb5f94a8f76b9478816e87f110ad9')}
versions={game:'5251500b8a5069c59a1e66ee89f476ea169a395f465311efbdb5b406b775a1b8','GameAssembly.dll':'db6b86e8329d5da0c0f3eaa2b5bbd06817f39c4d726ffb5e886e30e3effe8163','UnityPlayer.dll':'d935627d3ac843293f1c51ee9d85538191f0cb98def4271c1a29302b52a021d4',folder+'/il2cpp_data/Metadata/global-metadata.dat':'11fe8dafe7194aa413ad02383ecf3f8203183c81e6cfc1041e67db273a1a56a6'}

def require(test,reason):
 if not test:raise RuntimeError(reason)
def sha(p):
 with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def load(f):return json.loads(f.read_bytes())
def save(f,obj):
 tmp=f.with_suffix('.pending');tmp.write_text(json.dumps(obj,ensure_ascii=False),encoding='utf8');os.replace(tmp,f)
def cleanpath(p):
 require(p.resolve()==p and not p.is_symlink() and not p.is_junction(),'请勿使用目录链接：'+str(p))
def validate(src):
 require(all((src/k).is_file() for k in versions),'请选择包含日文游戏 EXE 的 Windows 官方游戏根目录')
 require(all(sha(src/k)==v for k,v in versions.items()),'客户端本体与已验证版本不同。已停止，未覆盖原版；请等待新版补丁。')
def fetch(name):
 url,expected=packages[name];local=data/name
 if not local.is_file() or sha(local)!=expected:
  print('从原始发布地址获取',name,flush=True)
  tmp=local.with_suffix('.download')
  for i in range(3):
   try:
    request=urllib.request.Request(url,headers={'User-Agent':'DotAbyssLite/1.0 (Windows x64; local installer)'})
    with urllib.request.urlopen(request,timeout=65) as resp,tmp.open('wb') as dst:shutil.copyfileobj(resp,dst,1024*512)
    require(sha(tmp)==expected,'SHA-256 不一致');os.replace(tmp,local);break
   except Exception as e:
    if i==2:raise RuntimeError(f'{name} 下载失败：{e}。请参照使用说明手动下载。')
    time.sleep(2)
 require(sha(local)==expected,'下载校验未通过');return local

def unpack(name,dst,prefix=''):
 with zipfile.ZipFile(fetch(name)) as z:
  for f in z.infolist():
   if f.is_dir() or not f.filename.startswith(prefix):continue
   rel=f.filename[len(prefix):];target=dst/rel
   require(target.resolve().is_relative_to(dst) and ':' not in rel,'非法文件名');target.parent.mkdir(parents=True,exist_ok=True)
   with z.open(f) as src,target.open('wb') as out:shutil.copyfileobj(src,out)

def source():
 repo=data/'Source';unpack('source.zip',repo/'tools','dotabyss-20261012/tools/')
 src=repo/'tools/client-mod/StoryViewer'
 for rel,(ops,expected) in load(app/'changes.json').items():
  f=src/rel;require(f.resolve().is_relative_to(src),'补丁路径异常');lines=f.read_text(encoding='utf-8-sig').splitlines(True) if f.exists() and rel!='Patches/SkipDisplay.cs' else []
  for i,j,v in reversed(ops):
   if isinstance(v,str):lines[i:j]=[v]
   else:
    for x,y,w in reversed(v):lines[i]=lines[i][:x]+w+lines[i][y:]
  buf=''.join(lines).encode();require(hashlib.sha256(buf).hexdigest()==expected,'源码校验失败 '+rel);f.write_bytes(buf)
 unpack('compiler.zip',data/'Compiler','tasks/net472/')

def compile_at(g,initial=False):
 src=data/'Source/tools/client-mod/StoryViewer';build=data/'Build';build.mkdir(exist_ok=True)
 refs=[]
 for d in [g/'dotnet',g/'BepInEx/core']+([] if initial else [g/'BepInEx/interop']):
  for f in d.glob('*.dll'):
   with f.open('rb') as stream:hdr=stream.read(4096)
   pe=int.from_bytes(hdr[60:64],'little')+24;off=pe+(112 if hdr[pe:pe+2]==b'\x0b\x02' else 96)+14*8
   if int.from_bytes(hdr[off:off+4],'little'):refs.append('/r:"'+str(f)+'"')
 def compile(name,files,relative,opts=[]):
  target=g/relative;target.parent.mkdir(parents=True,exist_ok=True);rsp=build/(name+'.rsp');dll=build/(name+'.dll');args=['/nostdlib+','/unsafe','/optimize','/target:library','/langversion:latest','/out:"'+str(dll)+'"',*refs,*opts,*['"'+str(f)+'"' for f in files]];rsp.write_text('\n'.join(args),encoding='utf-8-sig');cmd=[str(data/'Compiler/csc.exe'),'/nologo','/noconfig','@'+str(rsp)]
  proc=subprocess.run(cmd,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,creationflags=subprocess.CREATE_NO_WINDOW,timeout=120)
  if proc.returncode:raise RuntimeError(name+' 编译失败 '+proc.stdout.decode('utf8','replace')[:1800])
  temp=target.with_suffix('.tmp');shutil.copyfile(dll,temp);os.replace(temp,target)
 if initial:compile('FirstBuild',[app/'FirstBuild.cs'],'BepInEx/patchers/FirstBuild.dll');return
 require((g/'BepInEx/interop/Project.dll').exists(),'未生成代理程序集，请检查 BepInEx 日志和网络')
 ver=build/'version.cs';ver.write_text('[assembly:System.Reflection.AssemblyVersion("0.7.33.0")]');compile('StoryViewer',[*src.rglob('*.cs'),ver],viewer/'StoryViewer.dll',['/resource:"'+str(src/'canned/AbsfRuntimeConfig.dat')+'",StoryViewer.canned.AbsfRuntimeConfig.dat']);compile('MosaicTest',[app/'MosaicTest.cs'],'BepInEx/plugins/MosaicTest/MosaicTest.dll');save(data/'built.ok',{str(k):sha(g/k) for k in [viewer/'StoryViewer.dll',Path('BepInEx/plugins/MosaicTest/MosaicTest.dll')]})

def official(src):
 require(not(home.is_relative_to(src) or src.is_relative_to(home)),'请将本工具解压至官方游戏目录之外');validate(src)
 require((user/'DownloadCache').is_dir() and (user/'com.unity.addressables').is_dir(),'尚未发现本机资源清单。请先在官方客户端完成资源下载。')
 require((src/folder/'Caches').is_dir(),'缺少游戏资源包')

def localdata(tmp):
 from resources import catalog
 cat=catalog.pick_latest_catalog(user/'com.unity.addressables');pair=cat.with_suffix('.hash');pair=pair if pair.exists() else cat.with_suffix('.bin.hash');require(pair.exists(),'资源清单缺少哈希文件')
 for f in [cat,pair,*(user/'DownloadCache').glob('*.dat')]:
  t=tmp/'LocalData'/f.parent.name/f.name;t.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(f,t)
 return cat,pair

def generate(g,tmp,src,first):
 from resources import scan,commit,catalog
 cat,pair=localdata(tmp);p=g/viewer;plan=tmp/'plan';cache=Path(folder)/'Caches';missing=0;copied=0
 for r in catalog.parse_catalog(cat):
  require(all(len(x)==32 and set(x)<=set('0123456789abcdefABCDEF') for x in (r.cdn,r.md5_hex)),'清单路径异常');rel=cache/r.cdn/r.md5_hex/'__data';f=src/rel;t=g/rel
  if not t.is_file() and not first and f.is_file():
   t.parent.mkdir(parents=True,exist_ok=True);cleanpath(t.parent);partial=t.with_name('__data.new');shutil.copy2(f,partial);require(sha(partial)==sha(f),'资源复制失败');os.replace(partial,t);copied+=1
  if not t.is_file():missing+=1
 print('未匹配本地缓存项:',missing,'新增包:',copied,'。正在核对剧情资源……',flush=True)
 if first:
  (p/'previews').mkdir(parents=True);save(p/'stories.json',{'stories':[],'series':[]})
 proc=subprocess.run([sys.executable,'-IBS','-u','-X','utf8',str(app/'lite.py'),'scan-local',str(g),str(plan)],cwd=home)
 require(proc.returncode==0,'本地资源解析失败，请检查下载完整性。');info=load(plan/'report.json');require(not info['blocked'],'剧情资源不完整或数据结构变化：'+str(info['blocked'][:4]));require(not info['pending_images'],'未能生成部分预览：'+str(info['pending_images'][:2]));require(not info['retained'] or not first,'缺少剧情');seed=p/'catalog_seed';seed.mkdir(exist_ok=True)
 for f,suffix in [(cat,''),(pair,'.hash')]:
  rel='catalog_seed/catalog_1.bin'+suffix;target=plan/rel;target.parent.mkdir(exist_ok=True);shutil.copy2(tmp/'LocalData'/f.parent.name/f.name,target)
  if not (p/rel).exists() or sha(target)!=sha(p/rel):info['files'][rel]=[sha(p/rel) if (p/rel).exists() else None,sha(target)]
 save(plan/'report.json',info);commit(p,plan,tmp/'backup' if first else data/'Backups');rows=load(p/'stories.json')['stories'];require(len(rows)>0,'索引为空');return dict(source=str(src),stories=len(rows),covers=sum((p/'previews'/(r['k']+'.jpg')).exists() for r in rows),tavern=sum(r['s']=='tavern' and r['part']==1 for r in rows))

def install(src):
 official(src);require(not client.exists() and not state.exists(),'已存在 Client 或配置，不会覆盖，请在独立空目录重新安装。');require(len(str(home))<100,'请解压到更短的路径')
 items=[game,folder,'baselib.dll','GameAssembly.dll','UnityPlayer.dll','D3D12','UnityCrashHandler64.exe'];files=[]
 for n in items:
  f=src/n
  if not f.exists():continue
  cleanpath(f)
  if f.is_dir():
   for d,subs,names in os.walk(f):
    for sub in subs:require(not (Path(d)/sub).is_junction() and not (Path(d)/sub).is_symlink(),'不能复制链接目录')
    files.extend(Path(d)/x for x in names)
  else:files.append(f)
 total=sum(f.stat().st_size for f in files);require(shutil.disk_usage(home).free>total+2*1024**3,'磁盘空间不足，请预留游戏大小加 2 GiB')
 source();print('正在创建独立副本，不向官方目录写入。',flush=True)
 with tempfile.TemporaryDirectory(dir=home,prefix='Installing-') as td:
  tmp=Path(td);g=tmp/'Client';g.mkdir();unpack('bep.zip',g)
  for i,f in enumerate(files):
   require(not f.is_symlink(),'不支持链接文件');dst=g/f.relative_to(src);dst.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(f,dst)
   if i%10000==0:print('复制文件',i,'/',len(files),flush=True)
  validate(g);compile_at(g,True);config=g/'BepInEx/config';config.mkdir(exist_ok=True);shutil.copyfile(app/'defaults.ini',config/'dotabyss.storyviewer.cfg');result=generate(g,tmp,src,True);os.replace(g,client);save(state,result)
 print('安装完成。首次启动需要联网生成运行依赖和本地插件，可能需要数分钟。')

def main(mode):
 if mode=='install':return install(Path(sys.argv[2]).resolve())
 require(state.is_file(),'请先安装');src=Path(load(state)['source']);validate(client)
 if mode=='launch':
  if not (data/'built.ok').is_file() and (client/'BepInEx/interop/Project.dll').is_file():
   print('已发现代理，正在补全本地插件……',flush=True);compile_at(client)
  print('正在启动离线副本。请保持管理器打开，等待游戏退出。',flush=True);proc=subprocess.run([str(client/game)],cwd=client);require((data/'built.ok').is_file(),'本地构建未完成，请查阅 Data/build.log 和 Client/BepInEx/LogOutput.log');require(not proc.returncode,'游戏退出码 '+str(proc.returncode));return
 if mode=='sync':
  official(src)
  with tempfile.TemporaryDirectory(dir=home,prefix='Sync-') as td:save(state,generate(client,Path(td),src,False))
  return
 require(mode=='check','未知操作');p=client/viewer;rows=load(p/'stories.json')['stories'];from PIL import Image
 for r in rows:
  with Image.open(p/'previews'/(r['k']+'.jpg')) as im:im.load()
 for f in ['winhttp.dll','BepInEx/patchers/FirstBuild.dll',viewer/'catalog_seed/catalog_1.bin',viewer/'catalog_seed/catalog_1.bin.hash']:require((client/f).is_file(),str(f))
 if (data/'built.ok').exists():
  for rel,h in load(data/'built.ok').items():require(sha(client/rel)==h,'插件文件改变 '+rel)
 else:print('首次启动后才会生成剧情插件。')
 print('核心文件校验通过，索引及可解码预览图：',len(rows))
if __name__=='__main__':
 data.mkdir(exist_ok=True);mode=sys.argv[1]
 try:
  if mode=='scan-local':
   from resources import scan
   g=Path(sys.argv[2]).resolve();plan=Path(sys.argv[3]).resolve();require(g.is_relative_to(home) and plan.is_relative_to(home),'只允许本地临时目录');scan(g,g/viewer,plan)
  elif mode=='build':
   with (data/'build.log').open('w',encoding='utf8') as log,contextlib.redirect_stdout(log):
    try:compile_at(client);print('OK')
    except Exception:traceback.print_exc(file=log);raise
  else:
   with (data/'running.lock').open('a+b') as lock:
    lock.seek(0);msvcrt.locking(lock.fileno(),msvcrt.LK_NBLCK,1);main(mode)
 except Exception as ex:print('操作未完成:',str(ex),flush=True);(data/'error.log').write_text(traceback.format_exc(),encoding='utf8');sys.exit(1)
