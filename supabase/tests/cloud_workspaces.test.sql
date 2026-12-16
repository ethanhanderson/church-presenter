-- pgTAP tests for migration 20261114120000_cloud_workspaces.sql. Run with: supabase test db
-- Roles in the fixture: A owner, B admin, C editor of workspace W1. D owns W2 and is an outsider to W1.
-- E is an invitee with no membership. The whole file runs in one transaction and rolls back.
begin;
create extension if not exists pgtap with schema extensions;
select no_plan();

-- Fixture (as postgres, bypasses RLS) ------------------------------------------------------------------------
insert into auth.users (id, email) values
  ('a0000000-0000-0000-0000-00000000000a', 'a@test.com'),
  ('b0000000-0000-0000-0000-00000000000b', 'b@test.com'),
  ('c0000000-0000-0000-0000-00000000000c', 'c@test.com'),
  ('d0000000-0000-0000-0000-00000000000d', 'd@test.com'),
  ('e0000000-0000-0000-0000-00000000000e', 'e@test.com');

insert into cloud.workspaces (id, name, created_by) values
  ('11111111-1111-1111-1111-111111111111', 'W1', 'a0000000-0000-0000-0000-00000000000a'),
  ('22222222-2222-2222-2222-222222222222', 'W2', 'd0000000-0000-0000-0000-00000000000d');

insert into cloud.workspace_members (workspace_id, user_id, role) values
  ('11111111-1111-1111-1111-111111111111', 'a0000000-0000-0000-0000-00000000000a', 'owner'),
  ('11111111-1111-1111-1111-111111111111', 'b0000000-0000-0000-0000-00000000000b', 'admin'),
  ('11111111-1111-1111-1111-111111111111', 'c0000000-0000-0000-0000-00000000000c', 'editor'),
  ('22222222-2222-2222-2222-222222222222', 'd0000000-0000-0000-0000-00000000000d', 'owner');

-- Blobs the commits point at (commit_file checks that the object exists).
insert into storage.objects (bucket_id, name) values
  ('workspace-blobs', '11111111-1111-1111-1111-111111111111/' || repeat('a', 64)),
  ('workspace-blobs', '11111111-1111-1111-1111-111111111111/' || repeat('b', 64)),
  ('workspace-blobs', '11111111-1111-1111-1111-111111111111/' || repeat('c', 64));

-- Expired and revoked invites for D (as postgres).
insert into cloud.workspace_invites (workspace_id, email, role, token, invited_by, expires_at, revoked_at) values
  ('11111111-1111-1111-1111-111111111111', 'd@test.com', 'editor', 'expired-token', 'a0000000-0000-0000-0000-00000000000a', now() - interval '1 day', null),
  ('11111111-1111-1111-1111-111111111111', 'd@test.com', 'editor', 'revoked-token', 'a0000000-0000-0000-0000-00000000000a', now() + interval '1 day', now());

-- Constraints (as postgres) ----------------------------------------------------------------------------------
select throws_ok(
  $$insert into cloud.workspace_members (workspace_id, user_id, role)
    values ('11111111-1111-1111-1111-111111111111', 'd0000000-0000-0000-0000-00000000000d', 'owner')$$,
  '23505', null, 'a workspace cannot get a second owner');

select throws_ok(
  $$insert into cloud.workspace_files (workspace_id, path, sha256, size, revision, change_seq)
    values ('11111111-1111-1111-1111-111111111111', '../x', repeat('a', 64), 1, 1, 1)$$,
  '23514', null, 'table check rejects a path with a ".." segment');

select throws_ok(
  $$insert into cloud.workspace_files (workspace_id, path, sha256, size, revision, change_seq)
    values ('11111111-1111-1111-1111-111111111111', 'MachineState/x', repeat('a', 64), 1, 1, 1)$$,
  '23514', null, 'table check rejects a MachineState path');

select ok(
  cloud.is_valid_path('Presentations/Song/slides.json')
  and not cloud.is_valid_path('/abs') and not cloud.is_valid_path('a\b') and not cloud.is_valid_path('a/../b')
  and not cloud.is_valid_path('machinestate/x') and not cloud.is_valid_path('.cloud-trash/x')
  and not cloud.is_valid_path('a//b') and not cloud.is_valid_path('C:/x'),
  'is_valid_path accepts normal paths and rejects the bad shapes');

select ok(
  exists (select 1 from pg_publication_tables
          where pubname = 'supabase_realtime' and schemaname = 'cloud' and tablename = 'workspace_files'),
  'workspace_files is in the supabase_realtime publication');

select is(
  (select public from storage.buckets where id = 'workspace-blobs'), false,
  'workspace-blobs bucket is private');

-- Anonymous ---------------------------------------------------------------------------------------------------
set local role anon;
select throws_ok($$select * from cloud.workspaces$$, '42501', null, 'anon has no access to the cloud schema');
reset role;

-- Outsider D: RLS denies ----------------------------------------------------------------------------------------
set local role authenticated;
select set_config('request.jwt.claims', '{"sub":"d0000000-0000-0000-0000-00000000000d","email":"d@test.com"}', true);

select is_empty($$select * from cloud.workspaces where id = '11111111-1111-1111-1111-111111111111'$$,
  'non-member cannot read the workspace');
select is_empty($$select * from cloud.workspace_members where workspace_id = '11111111-1111-1111-1111-111111111111'$$,
  'non-member cannot read members');
select is_empty($$select * from cloud.workspace_invites where workspace_id = '11111111-1111-1111-1111-111111111111'$$,
  'non-member cannot read invites');
select is_empty($$select * from storage.objects where bucket_id = 'workspace-blobs'
                   and name like '11111111-1111-1111-1111-111111111111/%'$$,
  'non-member cannot read blobs');
select throws_ok(
  $$insert into storage.objects (bucket_id, name)
    values ('workspace-blobs', '11111111-1111-1111-1111-111111111111/' || repeat('d', 64))$$,
  '42501', null, 'non-member cannot upload a blob');
select throws_ok(
  $$select * from cloud.commit_file('11111111-1111-1111-1111-111111111111', 'a.json', 0, repeat('a', 64), 1, false, 'devD')$$,
  '42501', null, 'non-member cannot commit a file');
select throws_ok(
  $$insert into cloud.workspace_files (workspace_id, path, sha256, size, revision, change_seq)
    values ('22222222-2222-2222-2222-222222222222', 'a.json', repeat('a', 64), 1, 1, 1)$$,
  '42501', null, 'even an owner cannot insert workspace_files directly');
select throws_ok(
  $$update cloud.workspaces set name = 'x' where id = '22222222-2222-2222-2222-222222222222'$$,
  '42501', null, 'owner cannot update workspaces directly');

-- Editor C: commit_file ---------------------------------------------------------------------------------------
select set_config('request.jwt.claims', '{"sub":"c0000000-0000-0000-0000-00000000000c","email":"c@test.com"}', true);

select results_eq(
  $$select accepted, revision from cloud.commit_file('11111111-1111-1111-1111-111111111111',
      'Presentations/Song/slides.json', 0, repeat('a', 64), 10, false, 'devC')$$,
  $$values (true, 1::bigint)$$, 'first commit with base 0 is accepted at revision 1');

select results_eq(
  $$select accepted, revision, current_sha256 from cloud.commit_file('11111111-1111-1111-1111-111111111111',
      'Presentations/Song/slides.json', 0, repeat('b', 64), 11, false, 'devC')$$,
  $$values (false, 1::bigint, repeat('a', 64))$$, 'stale base 0 is rejected and returns the current values');

select results_eq(
  $$select sha256 from cloud.workspace_files where path = 'Presentations/Song/slides.json'$$,
  $$values (repeat('a', 64))$$, 'a rejected commit leaves the row unchanged');

select results_eq(
  $$select accepted, revision from cloud.commit_file('11111111-1111-1111-1111-111111111111',
      'Presentations/Song/slides.json', 1, repeat('b', 64), 11, false, 'devC')$$,
  $$values (true, 2::bigint)$$, 'commit with the current revision is accepted at revision 2');

select results_eq(
  $$select accepted, revision from cloud.commit_file('11111111-1111-1111-1111-111111111111',
      'Presentations/Song/other.json', 0, repeat('c', 64), 5, false, 'devC')$$,
  $$values (true, 1::bigint)$$, 'a second path commits at revision 1');

select ok(
  (select s.change_seq < o.change_seq
     from cloud.workspace_files s, cloud.workspace_files o
    where s.path = 'Presentations/Song/slides.json' and o.path = 'Presentations/Song/other.json'),
  'change_seq increases with each accepted commit');

select results_eq(
  $$select accepted, revision from cloud.commit_file('11111111-1111-1111-1111-111111111111',
      'Presentations/Song/other.json', 1, repeat('c', 64), 5, true, 'devC')$$,
  $$values (true, 2::bigint)$$, 'a delete is a tombstone commit');

select results_eq(
  $$select accepted, revision from cloud.commit_file('11111111-1111-1111-1111-111111111111',
      'Presentations/Song/other.json', 0, repeat('c', 64), 5, false, 'devC')$$,
  $$values (true, 3::bigint)$$, 'base 0 re-creates a deleted path');

select results_eq(
  $$select count(*) from cloud.list_changes('11111111-1111-1111-1111-111111111111', 0, 1000)$$,
  $$values (2::bigint)$$, 'list_changes returns both paths');

select results_eq(
  $$select path from cloud.list_changes('11111111-1111-1111-1111-111111111111', 0, 1)$$,
  $$values ('Presentations/Song/slides.json')$$, 'list_changes orders by change_seq and honours the limit');

select throws_ok(
  $$select * from cloud.commit_file('11111111-1111-1111-1111-111111111111', '../x', 0, repeat('a', 64), 1, false, 'devC')$$,
  '22023', 'invalid_path', 'commit_file rejects a ".." path');
select throws_ok(
  $$select * from cloud.commit_file('11111111-1111-1111-1111-111111111111', 'MachineState/x', 0, repeat('a', 64), 1, false, 'devC')$$,
  '22023', 'invalid_path', 'commit_file rejects a MachineState path');
select throws_ok(
  $$select * from cloud.commit_file('11111111-1111-1111-1111-111111111111', 'new.json', 0, repeat('f', 64), 1, false, 'devC')$$,
  'P0002', 'blob_missing', 'commit_file rejects a file whose blob is not uploaded');

select is(
  (select count(*) from storage.objects where bucket_id = 'workspace-blobs'), 3::bigint,
  'editor reads the workspace blobs');
select lives_ok(
  $$insert into storage.objects (bucket_id, name)
    values ('workspace-blobs', '11111111-1111-1111-1111-111111111111/' || repeat('e', 64))$$,
  'editor uploads a blob');
select is_empty(
  $$update storage.objects set name = name where bucket_id = 'workspace-blobs' returning 1$$,
  'blobs cannot be updated by clients (no update policy)');
-- Supabase's storage.protect_delete trigger blocks every direct SQL delete, so test the policy predicate instead.
select ok(
  not cloud.has_role('11111111-1111-1111-1111-111111111111', 'admin'),
  'editor fails the workspace_blobs_delete policy (admin+ only)');

select lives_ok(
  $$select cloud.register_device('11111111-1111-1111-1111-111111111111', 'dev-c', 'Sanctuary PC')$$,
  'editor registers a device');
select is(
  (select count(*) from cloud.workspace_devices), 1::bigint, 'editor reads devices');

-- Editor C cannot manage -------------------------------------------------------------------------------------
select throws_ok(
  $$select cloud.invite_member('11111111-1111-1111-1111-111111111111', 'e@test.com', 'editor')$$,
  '42501', 'forbidden', 'editor cannot invite');
select is_empty($$select * from cloud.workspace_invites$$, 'editor cannot read invites');
select throws_ok(
  $$select cloud.delete_workspace('11111111-1111-1111-1111-111111111111')$$,
  '42501', 'forbidden', 'editor cannot delete the workspace');
select throws_ok(
  $$select cloud.leave_workspace('22222222-2222-2222-2222-222222222222')$$,
  '42501', 'forbidden', 'a non-member cannot leave a workspace');

-- Admin B: invites -------------------------------------------------------------------------------------------
select set_config('request.jwt.claims', '{"sub":"b0000000-0000-0000-0000-00000000000b","email":"b@test.com"}', true);

select throws_ok(
  $$select cloud.invite_member('11111111-1111-1111-1111-111111111111', 'e@test.com', 'owner')$$,
  '22023', 'invalid_role', 'an invite cannot carry the owner role');
select lives_ok(
  $$select cloud.invite_member('11111111-1111-1111-1111-111111111111', ' E@Test.com ', 'editor')$$,
  'admin invites an email (stored lower-case)');
select throws_ok(
  $$select cloud.invite_member('11111111-1111-1111-1111-111111111111', 'c@test.com', 'editor')$$,
  '55000', 'already_member', 'inviting an existing member is refused');
select is(
  (select count(*) from cloud.workspace_invites where email = 'e@test.com'), 1::bigint,
  'admin reads the invite');
select lives_ok(
  $$select cloud.invite_member('11111111-1111-1111-1111-111111111111', 'f@test.com', 'editor')$$,
  'admin invites a second email');
select lives_ok(
  $$select cloud.revoke_invite((select id from cloud.workspace_invites where email = 'f@test.com'))$$,
  'admin revokes a pending invite');
select isnt(
  (select revoked_at from cloud.workspace_invites where email = 'f@test.com'), null,
  'the revoked invite has revoked_at');
select throws_ok(
  $$select cloud.revoke_invite((select id from cloud.workspace_invites where email = 'f@test.com'))$$,
  '55000', 'invite_closed', 'a revoked invite cannot be revoked again');
select throws_ok(
  $$select cloud.revoke_invite('99999999-9999-9999-9999-999999999999')$$,
  'P0002', 'invite_not_found', 'an unknown invite is not found');
select throws_ok(
  $$select cloud.set_member_role('11111111-1111-1111-1111-111111111111', 'a0000000-0000-0000-0000-00000000000a', 'editor')$$,
  '55000', 'owner_role_fixed', 'admin cannot change the owner role');
select throws_ok(
  $$select cloud.remove_member('11111111-1111-1111-1111-111111111111', 'a0000000-0000-0000-0000-00000000000a')$$,
  '55000', 'owner_cannot_be_removed', 'admin cannot remove the owner');

-- Accept: wrong email, expired, revoked, right email ----------------------------------------------------------
reset role;
select set_config('t.token', (select token from cloud.workspace_invites where email = 'e@test.com'), true);

set local role authenticated;
select set_config('request.jwt.claims', '{"sub":"d0000000-0000-0000-0000-00000000000d","email":"d@test.com"}', true);
select throws_ok($$select cloud.accept_invite(current_setting('t.token'))$$,
  '22023', 'invite_invalid', 'a different email cannot accept the invite');
select throws_ok($$select cloud.accept_invite('expired-token')$$,
  '22023', 'invite_invalid', 'an expired invite cannot be accepted');
select throws_ok($$select cloud.accept_invite('revoked-token')$$,
  '22023', 'invite_invalid', 'a revoked invite cannot be accepted');
select throws_ok($$select cloud.accept_invite('no-such-token')$$,
  '22023', 'invite_invalid', 'an unknown token cannot be accepted');

select set_config('request.jwt.claims', '{"sub":"e0000000-0000-0000-0000-00000000000e","email":"E@test.com"}', true);
select results_eq($$select cloud.accept_invite(current_setting('t.token'))$$,
  $$values ('11111111-1111-1111-1111-111111111111'::uuid)$$, 'the invited email accepts and joins');
select results_eq(
  $$select role::text from cloud.workspace_members where user_id = 'e0000000-0000-0000-0000-00000000000e'$$,
  $$values ('editor')$$, 'the invitee became an editor');
select throws_ok($$select cloud.accept_invite(current_setting('t.token'))$$,
  '22023', 'invite_invalid', 'an invite cannot be accepted twice');

-- Leave, owner rules, transfer ----------------------------------------------------------------------------------
select lives_ok($$select cloud.leave_workspace('11111111-1111-1111-1111-111111111111')$$, 'an editor leaves');
select is_empty($$select * from cloud.workspaces$$, 'a member who left sees nothing');

select set_config('request.jwt.claims', '{"sub":"a0000000-0000-0000-0000-00000000000a","email":"a@test.com"}', true);
select throws_ok($$select cloud.leave_workspace('11111111-1111-1111-1111-111111111111')$$,
  '55000', 'owner_cannot_leave', 'the owner cannot leave');
select throws_ok(
  $$select cloud.transfer_ownership('11111111-1111-1111-1111-111111111111', 'd0000000-0000-0000-0000-00000000000d')$$,
  'P0002', 'not_a_member', 'ownership cannot go to a non-member');
select lives_ok(
  $$select cloud.transfer_ownership('11111111-1111-1111-1111-111111111111', 'b0000000-0000-0000-0000-00000000000b')$$,
  'the owner transfers ownership to B');

reset role;
select results_eq(
  $$select user_id from cloud.workspace_members
     where workspace_id = '11111111-1111-1111-1111-111111111111' and role = 'owner'$$,
  $$values ('b0000000-0000-0000-0000-00000000000b'::uuid)$$, 'exactly one owner remains, and it is B');
select results_eq(
  $$select role::text from cloud.workspace_members
     where workspace_id = '11111111-1111-1111-1111-111111111111' and user_id = 'a0000000-0000-0000-0000-00000000000a'$$,
  $$values ('admin')$$, 'the old owner is now admin');

-- Review items: path rules, case collision, list_workspaces, invite token --------------------------------------
select ok(
  cloud.is_valid_path('Console/x') and cloud.is_valid_path('COM10.txt') and cloud.is_valid_path('aux2/x.json')
  and cloud.is_valid_path('a.b/c.json'),
  'is_valid_path still accepts names that only resemble reserved ones');
select ok(
  not cloud.is_valid_path('a:b') and not cloud.is_valid_path('C:/x') and not cloud.is_valid_path('f.txt:stream')
  and not cloud.is_valid_path('seg./x') and not cloud.is_valid_path('seg /x') and not cloud.is_valid_path('x/y.')
  and not cloud.is_valid_path('CON') and not cloud.is_valid_path('con.txt') and not cloud.is_valid_path('x/NUL.json')
  and not cloud.is_valid_path('com1') and not cloud.is_valid_path('LPT9.tmp') and not cloud.is_valid_path('a/Prn.tar.gz/b'),
  'is_valid_path rejects colon, trailing dot or space, and reserved device names');

select throws_ok(
  $$insert into cloud.workspace_files (workspace_id, path, sha256, size, revision, change_seq)
    values ('11111111-1111-1111-1111-111111111111', 'PRESENTATIONS/SONG/SLIDES.JSON', repeat('a', 64), 1, 1, 999999)$$,
  '23505', null, 'unique index rejects a path that differs only by case');

set local role authenticated;
select set_config('request.jwt.claims', '{"sub":"a0000000-0000-0000-0000-00000000000a","email":"a@test.com"}', true);

select throws_ok(
  $$select * from cloud.commit_file('11111111-1111-1111-1111-111111111111',
      'presentations/song/SLIDES.json', 0, repeat('c', 64), 1, false, 'devA')$$,
  '22023', 'path_case_collision', 'commit_file refuses a new path that differs only by case');
select results_eq(
  $$select accepted, revision from cloud.commit_file('11111111-1111-1111-1111-111111111111',
      'Presentations/Song/slides.json', 2, repeat('c', 64), 11, false, 'devA')$$,
  $$values (true, 3::bigint)$$, 'the exact existing path still commits');

select results_eq(
  $$select name, role::text, size_bytes, device_count from cloud.list_workspaces()$$,
  $$values ('W1', 'admin', 16::bigint, 1)$$,
  'list_workspaces shows the caller role, live bytes and device count');
select results_eq(
  $$select token is not null from cloud.workspace_invites where email = 'e@test.com'$$,
  $$values (true)$$, 'an admin reads the invite token');

select set_config('request.jwt.claims', '{"sub":"c0000000-0000-0000-0000-00000000000c","email":"c@test.com"}', true);
select is_empty($$select token from cloud.workspace_invites$$, 'an editor cannot read invite tokens');
select ok(
  (select not ('token' = any (proargnames)) from pg_proc where oid = 'cloud.list_members(uuid)'::regprocedure),
  'list_members does not expose the token');

select set_config('request.jwt.claims', '{"sub":"d0000000-0000-0000-0000-00000000000d","email":"d@test.com"}', true);
select results_eq($$select name from cloud.list_workspaces()$$, $$values ('W2')$$,
  'list_workspaces lists only the caller workspaces');
select is_empty($$select token from cloud.workspace_invites$$, 'an outsider cannot read invite tokens');
reset role;

-- Delete: soft delete hides the workspace ---------------------------------------------------------------------
set local role authenticated;
select set_config('request.jwt.claims', '{"sub":"a0000000-0000-0000-0000-00000000000a","email":"a@test.com"}', true);
select lives_ok($$select cloud.delete_workspace('11111111-1111-1111-1111-111111111111')$$, 'an admin deletes the workspace');
select is_empty($$select * from cloud.workspaces where id = '11111111-1111-1111-1111-111111111111'$$,
  'a deleted workspace is invisible');
select is_empty($$select * from cloud.workspace_files where workspace_id = '11111111-1111-1111-1111-111111111111'$$,
  'files of a deleted workspace are invisible');
select throws_ok(
  $$select * from cloud.commit_file('11111111-1111-1111-1111-111111111111', 'late.json', 0, repeat('a', 64), 1, false, 'devA')$$,
  '42501', null, 'a deleted workspace accepts no commits');

-- create_workspace ------------------------------------------------------------------------------------------------
select lives_ok($$select cloud.create_workspace('New workspace')$$, 'a signed-in user creates a workspace');
select results_eq(
  $$select role::text from cloud.workspace_members m join cloud.workspaces w on w.id = m.workspace_id
     where w.name = 'New workspace' and m.user_id = 'a0000000-0000-0000-0000-00000000000a'$$,
  $$values ('owner')$$, 'the creator is the owner');
select throws_ok($$select cloud.create_workspace('   ')$$, '23514', null, 'a blank name is rejected');

reset role;
select * from finish();
rollback;
