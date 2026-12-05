# Runs catalog + email-outbox SQL as the least-privilege API role (proves grants + behaviour). Needs /tmp/sql.json dump of Sql constants.
import json, re, uuid, datetime as dt, psycopg2
S = json.load(open('/tmp/sql.json'))
su = psycopg2.connect(dbname='sw_test', user='postgres', host='/var/run/postgresql'); su.autocommit = True; sc = su.cursor()
c = psycopg2.connect(dbname='sw_test', user='sportsweek_api', password='CHANGE_ME_BEFORE_APPLYING', host='127.0.0.1'); c.autocommit = True; cur = c.cursor()
RC = [0]
def q(n, **p):
    cur.execute(re.sub(r'@(\w+)', r'%(\1)s', S[n]), p); RC[0] = cur.rowcount
    try: return cur.fetchall()
    except psycopg2.ProgrammingError: return []
def ok(cond, label): print(('PASS ' if cond else 'FAIL ') + label); assert cond
def blocked(label, fn, code):
    try: fn(); print('FAIL (allowed): ' + label); assert False
    except psycopg2.Error as e: ok(e.pgcode == code, f'{label} -> {e.pgcode}')

sid = q('SportCreate', name='Volleyball', slug='volleyball', description='Net', min=6, max=12, active=True)[0][0]; ok(sid is not None, 'create sport as API role')
ok(q('SportCreate', name='Volleyball', slug='volleyball', description='x', min=6, max=12, active=True) == [], 'duplicate sport -> no row (on conflict do nothing)')
q('SportUpdate', id=sid, name='Volleyball', slug='volleyball', description='Updated', min=6, max=12, active=False); ok(RC[0] == 1, 'update/deactivate sport')
row = q('SportAdminById', id=sid)[0]; ok(row[6] is False and row[7] == 0 and row[8] == 0, 'admin view shows inactive, 0 tournaments, 0 teams')
ok(sid not in [r[0] for r in q('PublicSports')], 'inactive sport is hidden from the public site')
other = q('SportCreate', name='Squash', slug='squash', description=None, min=1, max=2, active=True)[0][0]
blocked('renaming onto an existing slug', lambda: q('SportUpdate', id=other, name='Volleyball', slug='volleyball', description=None, min=1, max=2, active=True), '23505')

tid = q('OpsTournamentCreate', sport=sid, name='Volley Cup', starts=None, ends=None, limit=8, third=True)[0][0]
ok(q('TournamentStatusOf', id=tid)[0][0] == 'Draft', 'new tournament is Draft')
blocked('deleting a sport that has a tournament (history protected)', lambda: q('SportDelete', id=sid), '23503')
q('TournamentDeleteDraft', id=tid); ok(RC[0] == 1, 'unused draft tournament deleted')
q('SportDelete', id=sid); ok(RC[0] == 1, 'sport with no tournaments deleted')
t2 = q('OpsTournamentCreate', sport=other, name='Squash Open', starts=None, ends=None, limit=8, third=False)[0][0]
owner = str(uuid.uuid4()); sc.execute("insert into profiles(id,email,email_normalized,display_name,email_verified) values (%s,'o@gmail.com','o@gmail.com','O',true)", (owner,))
q('TeamInsert', tournament=t2, owner=owner, name='Squashers', nameNormalized='squashers', department='CS', key='idem-sq-01')
q('TournamentDeleteDraft', id=t2); ok(RC[0] == 0, 'draft WITH a team cannot be deleted')
q('OpsTournamentStatus', id=t2, status='RegistrationOpen'); q('TournamentDeleteDraft', id=t2); ok(RC[0] == 0, 'non-draft tournament cannot be deleted')

# email outbox
sc.execute("insert into profiles(id,email,email_normalized,display_name,email_verified) values (gen_random_uuid(),'un@gmail.com','un@gmail.com','Unverified',false) returning id"); unv = sc.fetchone()[0]
e = dict(user=owner, type='team_approved', title='Falcons was approved', body='You are in', entityType='team', entityId='t-1')
q('EmailEnqueue', **e); ok(RC[0] == 1, 'email queued for a verified user')
q('EmailEnqueue', **e); ok(RC[0] == 0, 'same event is not queued twice (idempotent)')
q('EmailEnqueue', **{**e, 'user': str(unv)}); ok(RC[0] == 0, 'no email for an unverified address')
due = q('EmailClaimDue', limit=10); ok(len(due) == 1 and due[0][3] == 'Falcons was approved', 'claim returns the due message')
q('EmailMarkRetry', id=due[0][0], next=dt.datetime.now(dt.timezone.utc) + dt.timedelta(minutes=5), reason='provider_http_500')
ok(len(q('EmailClaimDue', limit=10)) == 0, 'a message scheduled for retry is not claimed early')
q('EmailMarkRetry', id=due[0][0], next=dt.datetime.now(dt.timezone.utc) - dt.timedelta(seconds=1), reason='provider_http_500')
d2 = q('EmailClaimDue', limit=10); ok(len(d2) == 1 and d2[0][5] == 2, 'due again after backoff with retry_count=2')
q('EmailMarkSent', id=d2[0][0]); ok(len(q('EmailClaimDue', limit=10)) == 0, 'sent message is never claimed again')
q('EmailEnqueue', **{**e, 'entityId': 't-2'}); d3 = q('EmailClaimDue', limit=10); q('EmailMarkFailed', id=d3[0][0], reason='provider_http_400')
sc.execute("select status, failure_reason from email_outbox where failure_reason like 'provider_http_400'"); ok(sc.fetchone() == ('failed', 'provider_http_400'), 'permanent failure recorded with redacted reason')
print('CATALOG + EMAIL SQL OK')
