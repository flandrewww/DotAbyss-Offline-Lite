"""Generate local indexes and game-version-specific code from the user's own files."""
from pathlib import Path
import hashlib
import json
import os
import re
import subprocess
import sys
import tempfile
import zipfile

HERE=Path(__file__).resolve().parent
GAME='ドットアビスX'
DATA=GAME+'_Data'


def check(ok,reason):
    if not ok:
        raise ValueError(reason)


def sha(p):
    with p.open('rb') as f:
        return hashlib.file_digest(f,'sha256').hexdigest()


def load(p):
    return json.loads(p.read_bytes())


def safe(p):
    check(p.resolve()==p and not p.is_junction() and not p.is_symlink() and
          (not p.is_file() or p.stat().st_nlink==1),'请移除安装位置的文件链接 '+p.name)
    return p


def put(p,b):
    safe(p)
    if p.is_file() and p.read_bytes()==b:
        return
    p.parent.mkdir(parents=True,exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=p.parent,delete=False) as f:
        f.write(b)
    try:
        os.replace(f.name,p)
    finally:
        Path(f.name).unlink(missing_ok=True)


def save(p,data):
    put(p,(json.dumps(data,ensure_ascii=False,separators=(',',':'))+'\n').encode())


def validate_rows(tables,shapes):
    check(isinstance(tables,dict) and shapes.keys() <= tables.keys(),'主表不完整或非 1.21.0')
    for name,shape in shapes.items():
        rows=tables[name]
        check(type(rows) is list,'主表格式异常 '+name)
        bounds=[{'i':2**31,'l':2**63,'s':None}[c] for c in shape]
        for row in rows:
            if type(row) is not list or len(row)!=len(bounds):
                raise ValueError('主表列数不兼容 '+name)
            for x,bound in zip(row,bounds):
                if not (type(x) is str if bound is None else type(x) is int and -bound<=x<bound):
                    raise ValueError('主表字段类型不兼容 '+name)
    for key,count in [('m_characters',98),('m_items',432),('m_dungeons',1102),
                      ('m_gachas',231),('m_character_skins',218)]:
        rows=tables[key]
        check(len(rows)>=count and len({r[0] for r in rows})==len(rows),'主表关键数据不完整 '+key)


def read_master(raw,shapes):
    import msgpack
    def unique(pairs):
        result={}
        for key,value in pairs:
            check(type(key) is str and key not in result,'主表键重复或异常')
            result[key]=value
        return result
    try:
        tables=msgpack.unpackb(raw,raw=False,object_pairs_hook=unique,max_array_len=100000,
                              max_map_len=1024,max_str_len=2**20,max_bin_len=2**20)
    except (ValueError,TypeError,OverflowError,RecursionError) as e:
        raise ValueError('主表损坏或格式不兼容') from e
    validate_rows(tables,shapes)
    return tables


def indexes(game,cat,master,out,tmp):
    import generate_video_pools as pools
    import battle_catalog as battle
    from build_probe_data import dungeon_detail
    pin=load(HERE/'inputs.json')
    raw=master.read_bytes()
    tables=read_master(raw,pin['shapes'])
    fingerprint=hashlib.sha256(raw).hexdigest()
    # Reuse also requires the same resource catalog, checked by the installer.
    story_tables={k:tables[k] for k in sorted(tables) if k.startswith('m_novel_')
                  or k in ('m_character_skins','m_side_stories','m_events')}
    story_hash=hashlib.sha256(json.dumps(story_tables,ensure_ascii=False,separators=(',',':')).encode()).hexdigest()
    spec=dict(version='1.21.0',master='master.dat',sha256=dict(master=fingerprint))
    save(out/'practice-version.json',spec)
    binding='namespace DotAbyssGacha; internal static class MasterBinding { internal const string Hash="'+fingerprint+'"; }'
    put(out/'MasterBinding.g.cs',binding.encode())
    print('正在从本机主表生成抽卡索引…',flush=True)
    pools.CATALOG=cat
    raw=cat.read_bytes()
    items=[]
    for m in re.finditer(rb'(?:skin_)?gacha_top_(\d{9}g?)_r18\.usm_([a-f0-9]{32})(?=.{32} \x00\x00\x00([a-f0-9]{32}))',raw,re.DOTALL):
        key,digest,cdn=(x.decode() for x in m.groups())
        check(raw[m.end()+16:m.end()+32].hex()==digest,'动画清单配对失败')
        rel=pools.CACHE/cdn/digest/m[0].decode()
        f=game/rel.relative_to('Client')
        if f.is_file() and f.stat().st_size:
            items.append(dict(path=rel.as_posix(),name=rel.name,size=f.stat().st_size,
                              kind='usm_r18',r18=True,gachaTopId=key))
    by_key={m['gachaTopId']:m for m in items}
    manifest=dict(schemaVersion=1,edition='X/R18',items=list(by_key.values()),count=len(by_key))
    assets=pools.asset_index()
    data=pools.build(tables,assets,manifest,game=game)
    check(len(data['pools'])==21 and len(data['portraits'])==82 and len(data['icons'])==211,
          '抽卡资源数量不匹配，请在正式版完成下载')
    backgrounds=[]
    for name,entry in assets.items():
        m=re.fullmatch('r18-only_icon_charaicon_gacha_bg_gachabg_([0-9]{7})',name)
        if m:
            backgrounds.append(dict(poolId=m[1],prefabBundles=[],r18PreviewIconBundles=[entry]))
    mapping=dict(schemaVersion=1,edition='X/R18',
                 resourcePolicy=dict(ordinaryVersionAllowed=False,requiredEdition='X/R18'),
                 confirmed=dict(backgroundPoolResources=backgrounds))
    check({x['background']['name'] for x in data['pools']} <=
          {x['r18PreviewIconBundles'][0]['name'] for x in backgrounds},'缺少抽卡背景')
    for name,doc in [('r18-assets',manifest),('ui-resource-map',mapping),('video-pools',data)]:
        save(out/('dotabyss.gacha.'+name+'.json'),doc)
    print('正在生成战斗数据…',flush=True)
    battle.root=HERE
    schema=load(HERE/'Research/MasterData/master-schema.json')
    def rows(key):
        names=[c['property_hint'] for c in schema[key]['columns']]
        return [dict(zip(names,r,strict=True)) for r in tables[key]]
    parts=[x for x in rows('m_dungeon_floor_parts') if x['m_dungeon_id']==1103501]
    stage=dungeon_detail(parts,rows('m_dungeon_floor_part_enemies'),{r['id']:r for r in rows('m_enemies')})
    detail=json.dumps(stage,ensure_ascii=False,separators=(',',':'))
    probe=('namespace StoryViewer { internal static class BattleProbeData { '
           'internal const long QuestId=1030501,BattleId=3012,DungeonId=1103501; '
           'internal const int PartyNo=1; internal const string PartyDetailJson="{\\"party_no\\":1}"; '
           'internal const string StageDetailJson='+json.dumps(detail)+'; } }')
    put(out/'BattleProbeData.g.cs',probe.encode())
    code='\r\n'.join(battle.generate(tables,spec))
    check(code.count('new Stage(')==1506,'战斗关卡数量异常')
    # No downloaded data may change executable code without a reviewed release.
    normalized=code.replace(fingerprint,'<MASTER>').encode()
    check(code.count(fingerprint)==1 and hashlib.sha256(normalized).hexdigest()==pin['battleHash'],
          '主表中的战斗数据已变化，请等待适配')
    put(out/'PracticeCatalog.g.cs',code.encode())
    return {'pools':len(data['pools']),'movies':len(by_key),'battles':1506,'storyHash':story_hash}


def story_index(game,cat,master,out,tmp):
    import resources
    print('正在从本地资源生成剧情预览，首次可能需要几分钟…',flush=True)
    original=tmp/'empty'
    save(original/'stories.json',dict(stories=[],series=[]))
    plan=tmp/'plan'
    report=resources.scan(game,original,plan,catalog_file=cat,master_file=master)
    check(not report['blocked'] and not report['pending_images'] and len(report['added'])==1660,
          '剧情资源不完整，请在正式客户端完成一键下载后再修复')
    for rel in report['files']:
        check(resources.safe(rel),'索引路径异常')
        p=out/rel
        p.parent.mkdir(exist_ok=True,parents=True)
        (plan/rel).replace(safe(p))
    return len(report['added'])


def managed(folder):
    for f in sorted(folder.glob('*.dll')):
        with f.open('rb') as fp:
            hdr=fp.read(4096)
        pe=int.from_bytes(hdr[60:64],'little')+24
        off=pe+(112 if hdr[pe:pe+2]==b'\x0b\x02' else 96)+14*8
        if int.from_bytes(hdr[off:off+4],'little'):
            yield f


def compile_local(lib,client,out,initial=False,interop=None):
    bep=client/'BepInEx'
    refs=[*managed(client/'dotnet'),*managed(bep/'core')]
    if not initial:
        interop=interop or bep/'interop'
        check((interop/'Project.dll').is_file(),'未生成本机代理程序集，请修复')
        refs.extend(managed(interop))
    def build(target,files,extra=()):
        tmp=work/target.name
        args=['/nostdlib+','/unsafe','/optimize+','/deterministic+','/target:library','/langversion:latest',
              '/utf8output',f'/out:"{tmp}"',*extra,*(f'/r:"{r}"' for r in refs),*(f'"{f}"' for f in files)]
        rsp=work/'compile.rsp'
        rsp.write_text('\n'.join(args),encoding='utf-8-sig')
        p=subprocess.run([lib/'Compiler/csc.exe','/nologo','/noconfig','@'+str(rsp)],
                         stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=240,
                         creationflags=subprocess.CREATE_NO_WINDOW)
        if p.returncode:
            raise RuntimeError(target.name+' 编译失败 '+p.stdout.decode('utf8','replace')[:570])
        target.parent.mkdir(parents=True,exist_ok=True)
        tmp.replace(safe(target))
    with tempfile.TemporaryDirectory(dir=lib) as td:
        work=Path(td)
        if initial:
            build(out/'FirstBuild.dll',[HERE/'FirstBuild.cs'])
            return
        for mode,sources in load(HERE/'orders.json').items():
            for name,files in sources.items():
                extra=[]
                if name=='GachaSimulator':
                    extra=['/define:GACHA_TRIAL,LITE_LOCAL_MASTER']
                if name=='BattlePractice':
                    extra=['/r:"'+str(out/'Battle/StoryViewer.dll')+'"']
                src=[lib/'Sources'/p for p in files]
                if name=='GachaSimulator':
                    src.insert(0,lib/'Local/MasterBinding.g.cs')
                if mode=='Battle':
                    src.insert(0,lib/'Local'/('PracticeCatalog.g.cs' if name=='BattlePractice' else 'BattleProbeData.g.cs'))
                build(out/mode/(name+'.dll'),src,extra)
