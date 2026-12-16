import json,collections,re,sys
def load(base):
    p=base+'/AION2/Content/Data/Table/'
    g=lambda t: json.load(open(p+t+'.json',encoding='utf-8'))['Properties']['Data']
    se={x['ID']['Value']:x for x in g('SkillEffect')}
    lv=collections.defaultdict(dict)
    for x in g('SkillEffectLv'): lv[x['SkillEffectLvGroupId']][x['SkillEffectLv']]=x['EffectValueList']
    sk={x['ID']['Value']:x for x in g('Skill')}
    ac=g('SkillAcquireData')
    return se,lv,sk,ac
O=load(sys.argv[1]); N=load(sys.argv[2])
cls={}
for x in N[3]+O[3]:
    c=x['ClassType'].split('::')[1]
    if c not in('None','Tutorial'): cls[x['SkillId']['Value']]=c
fam={}
for sid,c in cls.items(): fam[sid//10000]=c
def dmg(S,eid):
    se,lv,sk,ac=S
    e=se.get(eid)
    if not e or 'Damage' not in e['EffectType']: return None
    v=e['EffectValueList']; grp=e['SkillEffectLvGroupId']
    if grp!='None' and grp in lv:
        m=max(lv[grp]); v=lv[grp][m]
    try: return float(v[0])
    except: return None
BYG={}
def idx(S):
    d=collections.defaultdict(list)
    for eid in S[0]: d[eid//10].append(eid)
    return d
IO=idx(O);IN=idx(N)
def groups(S,sid):
    out=[]
    for t in S[2][sid]['SkillEffectTimeDataList']:
        g=t['SkillEffectGroupId']['Value']
        if g: out.append(g)
    return out
def skilldmg(S,sid):
    tot=0;n=0
    for g in groups(S,sid):
        for eid in (IO if S is O else IN).get(g,[]):
            d=dmg(S,eid)
            if d is not None: tot+=d;n+=1
    return tot,n
l=json.load(open('/home/ralf/aion2-data/dec_1216/l10n/l10n_de-DE.json',encoding='utf-8'))
rows=[]
for sid in sorted(set(O[2])&set(N[2])):
    c=fam.get(sid//10000)
    if not c or not 11000000<=sid<20000000: continue
    if sid not in O[2] or sid not in N[2]: continue
    a,na=skilldmg(O,sid); b,nb=skilldmg(N,sid)
    if na==0 and nb==0: continue
    name=l.get(f'SkillString_STR_SKILL_PC_{c.upper()}_{sid}_skill_name') or l.get(f'SkillString_STR_SKILL_PC_{c.upper()}_{sid//10000*10000}_skill_name','?')
    cdo=O[2][sid]['NeedCoolTime']; cdn=N[2][sid]['NeedCoolTime']
    rows.append((c,sid,name,a,b,cdo,cdn))
json.dump(rows,open('/tmp/claude-1000/sk/rows.json','w'),ensure_ascii=False)
print(len(rows))
by=collections.defaultdict(list)
for r in rows: by[r[0]].append(r)
import statistics
for c,rs in by.items():
    ch=[r for r in rs if abs(r[3]-r[4])>0.5]
    ratios=[r[4]/r[3] for r in ch if r[3]>0]
    print(c,len(rs),'dmg changed',len(ch),'median x%.2f'%(statistics.median(ratios) if ratios else 1),'cd changed',sum(1 for r in rs if r[5]!=r[6]))
