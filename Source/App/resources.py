from pathlib import Path
import sys, json, os, hashlib, re, shutil, tempfile, datetime, importlib.util, contextlib, io
here=Path(__file__).resolve().parent
repo=here.parent/'Data/Source'
if here.parent.name=='Program':
    repo=here.parents[1]/'Library/Data/Source'
sys.path[:0]=[str(repo),str(repo/'tools/client-mod')]
from tools import scenario, extract, export, paths, catalog, masterdata, story
import gen_stories_json as gen, UnityPy
from PIL import Image
spec=importlib.util.spec_from_file_location('preview',repo/'tools/make-previews.py');pv=importlib.util.module_from_spec(spec);spec.loader.exec_module(pv)

def require(ok,reason):
    if not ok:raise ValueError(reason)
def sha(f):
    if not f.exists():return None
    with f.open('rb') as fp:return hashlib.file_digest(fp,'sha256').hexdigest()
def read(f):return json.loads(f.read_bytes())
def save(f,j):f.write_text(json.dumps(j,ensure_ascii=False,indent=1),encoding='utf8')
def stamp():return datetime.datetime.now().strftime('%Y%m%d-%H%M%S-%f')
def atomic(src,dst):
    with tempfile.NamedTemporaryFile(dir=dst.parent,delete=False) as tmp:tmp.write(src.read_bytes())
    os.replace(tmp.name,dst)
def validkey(k):return re.fullmatch('[a-z]{2,5}_[a-z0-9]+',k)
def safe(rel):return rel in ('stories.json','sv-assets.json','catalog_seed/catalog_1.bin','catalog_seed/catalog_1.bin.hash') or re.fullmatch(r'previews/[a-z]{2,5}_[a-z0-9]+\.jpg',rel)

def snapshot(plugin):
    require(not plugin.is_junction() and not (plugin/'previews').is_junction(),'不支持链接目录')
    return {f.relative_to(plugin).as_posix():sha(f) for f in [plugin/'stories.json',plugin/'sv-assets.json',*sorted((plugin/'previews').glob('*.jpg'))]}

def rollback(plugin,b):
    tx=read(b/'transaction.json');require(tx['plugin']==str(plugin),'备份目标不同')
    for rel,(old,new) in tx['files'].items():
        require(safe(rel) and sha(plugin/rel) in (old,new) and sha(b/rel)==old,'文件已另行改变或备份损坏: '+rel)
    for rel,(old,new) in reversed(list(tx['files'].items())):
        dst=plugin/rel
        if old:atomic(b/rel,dst)
        elif dst.exists():os.replace(dst,b/(rel+'.withdrawn'))
        require(sha(dst)==old,'回退失败 '+rel)
    (b/'rolled-back').touch();print('已回退',b)

def commit(plugin,plan,backup):
    info=read(plan/'report.json');require(info['plugin']==str(plugin) and snapshot(plugin)==info['before'],'当前文件变化，请重新扫描')
    require(not info['blocked'],'缺少脚本或主数据，请先补齐资源')
    for path,h in info['inputs'].items():require(sha(Path(path))==h,'源数据变化，请重新扫描')
    if not info['files']:print('无需更新');return
    b=backup/stamp();(b/'previews').mkdir(parents=True)
    (b/'catalog_seed').mkdir()
    for rel,(old,new) in info['files'].items():
        require(safe(rel) and sha(plan/rel)==new and new,'候选文件校验失败')
        if old:shutil.copy2(plugin/rel,b/rel);require(sha(b/rel)==old,'备份校验失败')
    save(b/'transaction.json',{'plugin':str(plugin),'files':info['files']})
    try:
        for rel,(old,new) in info['files'].items():
            require(sha(plugin/rel)==old,'安装过程中源文件改变')
            atomic(plan/rel,plugin/rel);require(sha(plugin/rel)==new,'写入失败')
        (b/'complete').touch();print('已更新，恢复点:',b)
    except BaseException:
        rollback(plugin,b);raise

def scan(game,plugin,plan,*,catalog_file=None,master_file=None):
    plan.mkdir(parents=True);(plan/'previews').mkdir()
    if True:
        class Local(paths.Paths):
            @property
            def user_data_dir(self):return plan.parent/'LocalData'
        p=Local(game,plan)
    else:p=paths.discover(game,plan)
    cat=catalog_file or catalog.pick_latest_catalog(p.catalog_dir);original=plugin/'stories.json';data=read(original);prev={r['k']:r for r in data['stories']}
    require(len(prev)==len(data['stories']) and all(validkey(k) for k in prev),'原索引异常')
    before=snapshot(plugin);inputs={str(f):sha(f) for f in [cat,*([master_file] if master_file else p.download_cache_dir.glob('*.dat'))]}
    md=masterdata.load_master_data(p.download_cache_dir,explicit=master_file);idx=story.build_story_index(md)
    for e in idx['entries']:
        if 'costume' in e and e['key'].startswith('hmr_'):e['series']='tavern'
    for r in md.tables['m_novel_others']:
        if r[3].startswith('evs_'):idx['entries'].append(dict(key=r[3],series='side',chapter=int(r[3][4:11]),chapter_name=r[2],title=r[4],desc=r[5],r18=False))
    meta={e['key']:e for e in idx['entries']};skins={r[0]:r[4] for r in md.tables['m_character_skins']};costumes={r[2][:-1]:(skins[r[1]],r[1]) for r in md.tables['m_novel_character_skins']}
    scripts={};assets={'bg':{},'charastand':{},'story':{}};missing=[];warn=[];blocked=[];deferred=[]
    def loc(r):
        require(re.fullmatch('[a-fA-F0-9]{32}',r.cdn) and re.fullmatch('[a-fA-F0-9]{32}',r.md5_hex),'资源路径异常');return p.cache_dir/r.cdn/r.md5_hex/'__data'
    records=catalog.parse_catalog(cat)
    for r in records:
        hit=re.search(r'_([a-z]{2,5}_[0-9a-z]+)_\1\.txt_',r.asset_hint or '')
        if hit:
            k=hit[1];f=loc(r)
            if f.is_file() and f.stat().st_size>16:scripts[k]=f
            else:missing.append(k)
        kind=export.classify(r)
        if kind in assets:
            key=extract.id_for(r,kind)
            if kind=='story':key=key.lower().removeprefix('story_s_')
            if re.fullmatch('[a-zA-Z0-9_-]+',key):assets[kind][key]=r
    require(scripts,'未发现任何剧情脚本');blocked=sorted(set(missing)-scripts.keys());removed=sorted(prev.keys()-scripts.keys());warn.extend('旧条目保留 '+k for k in removed)
    for k in meta.keys()-scripts.keys():warn.append('主数据未匹配本地脚本 '+k)
    for k,f in scripts.items():
        with f.open('rb') as fp:
            if fp.read(7)!=b'UnityFS':blocked.append(k)
    gen.MANIFEST=plan/'manifest.json';gen.OUT=plan/'generated.json';save(gen.MANIFEST,{'stories':idx,'scripts':dict.fromkeys(sorted(scripts),True)})
    orig=gen.build_zh_map
    with contextlib.redirect_stdout(io.StringIO()):zh=orig()
    for r in prev.values():
        for field in ('t','c','ch'):
            if r[field] and r[field+'z']:zh.setdefault(r[field],r[field+'z'])
    try:
        gen.build_zh_map=lambda:zh
        with contextlib.redirect_stdout(io.StringIO()):gen.main()
    finally:gen.build_zh_map=orig
    payload=read(gen.OUT);rows=payload['stories'];require(len(rows)==len(scripts)==len({r['k'] for r in rows}),'重复或缺失剧情')
    for row in rows:
        k=row['k'];old=prev.get(k);e=meta.get(k) or meta.get(k[:-1]+'1') or meta.get(k[:-1],{})
        if not row['s'] and not old and k!='hmr_live2dcheck':blocked.append('未知分类 '+k)
        if k[:-1] in costumes:
            name,num=costumes[k[:-1]];row.update(ch='衣装 '+name,chz=f'特殊剧情 衣装 {name} {num}')
        if old:
            if not row['s'] or k[:-1] in {x[:-1] for x in removed}:row.update(old)
            else:
                for field in ('t','c','ch'):
                    if old[field]==row[field]:row[field+'z']=old[field+'z'] or row[field+'z']
                if old['t']==row['t']:row['dz']=old['dz'] or row['dz']
                if old['c']==row['c'] and old['ch']==row['ch']:row['g']=old['g']
        if not row['dz']:row['dz']=e.get('desc') or ''
    rows.extend(prev[k] for k in removed)
    for s in payload['series']:s['count']=sum(r['s']==s['key'] for r in rows)
    added=sorted(scripts.keys()-prev.keys());changed=[r['k'] for r in rows if r['k'] in prev and r!=prev[r['k']]]
    if not Path(pv.FONT_REG).exists():
        font=next((str(Path(os.environ['WINDIR'])/'Fonts'/n) for n in ['YuGothM.ttc','meiryo.ttc','msgothic.ttc','arial.ttf'] if (Path(os.environ['WINDIR'])/'Fonts'/n).exists()),None)
        pv.FONT_REG=pv.FONT_BOLD=pv.FONT_FALLBACK=font
    pv.OUTPUT=str(plan);fonts={k:pv.load_font(f,n) for k,f,n in [('tag',pv.FONT_REG,12),('title',pv.FONT_BOLD,19),('meta',pv.FONT_REG,11)]};labels={r['key']:r['label'] for r in payload['series']};files={};native={}
    def use(r):
        f=loc(r);require(f.is_file(),r.asset_hint);inputs[str(f)]=sha(f);return f
    def render(row,file):
        k=row['k'];f=scripts[k];inputs[str(f)]=sha(f);txt=scenario.load_script_text(f);require(txt,'脚本不可读')
        if row['s']=='tavern':
            group=k[:-1];second=group+'2'
            if group not in native:
                f2=scripts[second];inputs[str(f2)]=sha(f2);require(re.search(r'(?im)^l2dshow,l2d_'+second[4:]+r'(?:,|\s|$)',scenario.load_script_text(f2)),'第二段模型不匹配')
                env=UnityPy.load(str(use(assets['story'][group])));sprites=[o.read() for o in env.objects if o.type.name=='Sprite'];require(len(sprites)==1 and sprites[0].m_Name.lower()=='story_s_'+group,'图片不匹配');native[group]=sprites[0].image.convert('RGB')
            native[group].save(file,quality=96,subsampling=0,optimize=True);return
        sc=scenario.parse_script(txt);e=meta.get(k) or meta.get(k[:-1]+'1',{});art=str(e.get('art_id') or '')
        arts=[x[2] for x in sc.get('ev',[]) if x[0]=='+' and len(x)>2]+sc.get('arts',[]);bgs=[x[1] for x in sc.get('ev',[]) if x[0]=='b']+sc.get('bgs',[])
        a=next((x for x in arts if x in assets['charastand'] and x[:6]==k[4:10]),None) or next((x for x in [art,art+'G']+arts if x in assets['charastand']),None);bg=next((x for x in bgs if x in assets['bg'] and x!='abg18200a'),None);
        if not a and not bg and k=='mas_1001090802':a,bg='2049001','abg30000a'
        for kind,n in [('charastand',a),('bg',bg)]:
            if not n or (plan/kind/(n+'.png')).exists():continue
            r=assets[kind][n];src=use(r)
            if kind=='bg':extract.export_simple(src,plan,kind,n,r)
            else:extract.export_charastand(src,plan,n,r)
        cache=pv.AssetCache()
        if a:cache._chara_index[a]=a+'.png';require(cache.chara(a) is not None,'立绘不可读')
        if bg:require(cache.bg(bg) is not None,'背景不可读')
        pv.compose(row,{'arts':[a],'bgs':[bg]},cache,labels.get(row['s'],'其他'),fonts).save(file,quality=82,optimize=True)
    def fingerprints(records):
        result={}
        for r in records:
            hit=re.search(r'_([a-z]{2,5}_[0-9a-z]+)_\1\.txt_',r.asset_hint or '')
            if hit:result['script/'+hit[1]]=r.md5_hex
            kind=export.classify(r)
            if kind in assets:result[kind+'/'+extract.id_for(r,kind).lower().removeprefix('story_s_')]=r.md5_hex
        return result
    state=plugin/'sv-assets.json';current=fingerprints(records)
    prior=read(state) if state.exists() else {}
    diff={i for i in current if prior.get(i)!=current[i]};artchanges=[i.split('/')[1] for i in diff if i.startswith(('charastand/','bg/'))]
    for row in rows:
        k=row['k'];rel='previews/'+k+'.jpg';dst=plan/rel
        if k in removed:continue
        refresh='script/'+k in diff
        if row['s']=='tavern':refresh='story/'+k[:-1] in diff or 'script/'+k[:-1]+'2' in diff
        elif artchanges and not refresh:
            text=(scenario.load_script_text(scripts[k]) or '').lower()+' '+str(meta.get(k,{}).get('art_id','')).lower()
            refresh=any(x in text or (x.endswith('g') and x[:-1] in text) for x in artchanges)
        if not refresh and k not in added and k not in changed and rel in before:
            try:
                with Image.open(plugin/rel) as im:im.load()
                continue
            except OSError:pass
        try:
            if len(files)%100==0:print('生成本地预览',len(files),'/',len(rows),flush=True)
            render(row,dst)
            with Image.open(dst) as im:im.load()
            if sha(dst)!=before.get(rel):files[rel]=[before.get(rel),sha(dst)]
        except Exception as exc:deferred.append(k+' '+str(exc))
    if diff:
        save(plan/'sv-assets.json',current);files['sv-assets.json']=[before['sv-assets.json'],sha(plan/'sv-assets.json')]
    if added or changed:
        (plan/'stories.json').write_text(json.dumps(payload,ensure_ascii=False,separators=(',',':')),encoding='utf8');files['stories.json']=[before['stories.json'],sha(plan/'stories.json')]
    report=dict(plugin=str(plugin),added=added,changed=changed,retained=removed,blocked=blocked,warnings=warn,pending_images=deferred,files=files,inputs=inputs,before=before)
    save(plan/'report.json',report);summary=f'剧情 {len(prev)} → {len(rows)}，新增 {len(added)}，元数据变化 {len(changed)}，旧项保留 {len(removed)}，补图 {sum(i.startswith("previews/") for i in files)}，暂缺图 {len(deferred)}，阻止应用 {len(blocked)}'
    print(summary,plan);(plan/'summary.txt').write_text('\n'.join([summary,*['新增 '+k for k in added],*['更新 '+k for k in changed],*warn,*deferred,*blocked]),encoding='utf-8-sig');return report
