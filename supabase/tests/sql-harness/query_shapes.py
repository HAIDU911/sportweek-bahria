# For every SQL constant that feeds a record: run it on PostgreSQL with dummy parameters and compare the RESULT COLUMNS and TYPES
# with the record's constructor parameters (names ignoring case/underscores, any order). Needs /tmp/sql.json, /tmp/shapes.json, /tmp/query_types.json
# (produced by the reflection dump in /tmp/sqldump — see README). This is what proves the data layer will materialise rows on first run.
import json, re, uuid, psycopg2
S = json.load(open('/tmp/sql.json')); SH = json.load(open('/tmp/shapes.json')); QT = json.load(open('/tmp/query_types.json'))
c = psycopg2.connect(dbname='sw_test', user='postgres', host='/var/run/postgresql'); c.autocommit = False; cur = c.cursor()
# queries that write need realistic values; every query runs inside a transaction that is rolled back, so nothing persists
OVERRIDES = {'ProfileUpsert': dict(id=str(uuid.uuid4()), googleSubject='g-1', email='shape@gmail.com', emailNormalized='shape@gmail.com', displayName='Shape', avatarUrl=None, role='Captain', roleSource='test', emailVerified=True)}
OID = {2950: 'Guid', 23: 'Int32', 20: 'Int64', 21: 'Int16', 16: 'Boolean', 25: 'String', 1043: 'String', 1184: 'DateTime', 1114: 'DateTime', 3802: 'String'}
OK = {'Int32': {'Int32', 'Int64', 'Int16'}, 'Int32?': {'Int32', 'Int64', 'Int16'}}
norm = lambda s: s.replace('_', '').lower()
bad = 0
for q, types in sorted(QT.items()):
    sql = S[q]; names = set(re.findall(r'@(\w+)', sql))
    params = {n: (str(uuid.uuid4()) if n in ('id','owner','tournament','sport','actor','user','team') else 5 if n in ('size','limit') else 0 if n=='offset' else [] if n=='normalized' else None) for n in names}
    params.update(OVERRIDES.get(q, {}))
    cur.execute(re.sub(r'@(\w+)', r'%(\1)s', sql), params)
    cols = [(d.name, OID.get(d.type_code, f'oid{d.type_code}')) for d in cur.description]
    cur.fetchall(); c.rollback()
    for t in types:
        ps = SH[t]; pn = {norm(p['name']): p for p in ps}; cn = {norm(n): ty for n, ty in cols}
        missing = [p['name'] for p in ps if norm(p['name']) not in cn]
        problems = [f"missing column for {m}" for m in missing]
        for n, ty in cols:
            p = pn.get(norm(n))
            if not p: continue
            want = p['type'].rstrip('?')
            if ty != want and ty not in (OK.get(p['type'], ())) and not (want == 'DateTime' and ty == 'DateTime'):
                problems.append(f"{n}: column is {ty} but {t}.{p['name']} is {p['type']}")
        extra = [n for n, _ in cols if norm(n) not in pn]
        if problems: bad += 1; print(f'FAIL {q} -> {t}: ' + '; '.join(problems))
        else: print(f'PASS {q:28s} -> {t:22s} ({len(ps)} params' + (f', ignores {extra}' if extra else '') + ')')
print(f'\n{len(QT)} queries checked, {bad} problem(s)'); assert bad == 0
