-- ChurchPresenter cloud workspaces: schema `cloud`.
--
-- Intent: a cloud workspace keeps a copy of one local content root and syncs every machine that joined it.
-- The sync unit on the wire is one file (relative path). Bytes live in Storage bucket `workspace-blobs`,
-- addressed by SHA-256. Metadata lives in cloud.workspace_files. All writes go through security definer RPCs.
-- Clients never write tables directly: no insert, update, or delete grant exists on any cloud table.

create schema if not exists cloud;
comment on schema cloud is
  'ChurchPresenter cloud workspaces. Exposed to the Data API; tables are read-only for clients, writes use RPCs.';

-- ---------------------------------------------------------------------------------------------------------
-- Types and sequences
-- ---------------------------------------------------------------------------------------------------------

create type cloud.workspace_role as enum ('owner', 'admin', 'editor');
comment on type cloud.workspace_role is
  'Workspace role. Order of power: owner > admin > editor. Use cloud.role_rank for comparisons, not enum order.';

create sequence cloud.change_seq as bigint;
comment on sequence cloud.change_seq is
  'Global change counter. cloud.commit_file takes the next value for every accepted write.';

-- ---------------------------------------------------------------------------------------------------------
-- Pure helper functions (no table access)
-- ---------------------------------------------------------------------------------------------------------

create function cloud.role_rank(r cloud.workspace_role)
returns integer
language sql
immutable
set search_path = ''
as $$
  select case r when 'owner' then 3 when 'admin' then 2 when 'editor' then 1 else 0 end
$$;
comment on function cloud.role_rank(cloud.workspace_role) is 'Numeric power of a role: owner 3, admin 2, editor 1.';

create function cloud.is_valid_path(p text)
returns boolean
language sql
immutable
set search_path = ''
as $$
  select p is not null
    and char_length(p) between 1 and 1024
    and p !~ '^/'                            -- relative
    and p !~ '/$'                            -- names a file, not a folder
    and position(chr(92) in p) = 0           -- forward slashes only (no backslash)
    and p !~ '//'                            -- no empty segment
    and p !~ '(^|/)\.{1,2}(/|$)'             -- no "." or ".." segment
    and p !~ '[[:cntrl:]]'                   -- no control characters
    and p !~ '^[A-Za-z]:'                    -- no drive letter
    and p !~* '^MachineState(/|$)'           -- per-machine state never syncs (I50); Windows is case-insensitive
    and p !~* '^\.cloud-trash(/|$)'          -- local trash folder never syncs
$$;
comment on function cloud.is_valid_path(text) is
  'True when p is a legal sync path: relative, forward slashes, no dot segments, not under MachineState/ or .cloud-trash/.';

create function cloud.blob_workspace(object_name text)
returns uuid
language sql
immutable
set search_path = ''
as $$
  select case
    when object_name ~ '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/[0-9a-f]{64}$'
      then split_part(object_name, '/', 1)::uuid
    else null
  end
$$;
comment on function cloud.blob_workspace(text) is
  'Workspace id of a storage object name "<workspace_id>/<sha256>", or null if the name has another shape. Never raises.';

-- ---------------------------------------------------------------------------------------------------------
-- Tables
-- ---------------------------------------------------------------------------------------------------------

create table cloud.workspaces (
  id         uuid primary key default gen_random_uuid(),
  name       text not null check (char_length(btrim(name)) between 1 and 120),
  created_by uuid not null references auth.users (id),
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now(),
  deleted_at timestamptz
);
comment on table cloud.workspaces is
  'One row per cloud workspace. deleted_at is a soft delete: a deleted workspace is invisible to every client.';
comment on column cloud.workspaces.created_by is
  'Creator. References auth.users without cascade, so deleting that user is blocked until the workspace is removed.';

create table cloud.workspace_members (
  workspace_id uuid not null references cloud.workspaces (id) on delete cascade,
  user_id      uuid not null references auth.users (id) on delete cascade,
  role         cloud.workspace_role not null,
  joined_at    timestamptz not null default now(),
  primary key (workspace_id, user_id)
);
create unique index workspace_members_one_owner on cloud.workspace_members (workspace_id) where role = 'owner';
create index workspace_members_user_idx on cloud.workspace_members (user_id);
comment on table cloud.workspace_members is
  'Membership and role. Invariant: a live workspace has exactly one owner. The partial unique index gives "at most one"; the RPCs give "at least one".';

create table cloud.workspace_invites (
  id           uuid primary key default gen_random_uuid(),
  workspace_id uuid not null references cloud.workspaces (id) on delete cascade,
  email        text not null check (email = lower(email) and email = btrim(email) and char_length(email) <= 254),
  role         cloud.workspace_role not null check (role <> 'owner'),
  token        text not null unique default replace(gen_random_uuid()::text || gen_random_uuid()::text, '-', ''),
  invited_by   uuid not null references auth.users (id) on delete cascade,
  created_at   timestamptz not null default now(),
  expires_at   timestamptz not null default now() + interval '7 days',
  accepted_at  timestamptz,
  revoked_at   timestamptz
);
create index workspace_invites_workspace_idx on cloud.workspace_invites (workspace_id);
comment on table cloud.workspace_invites is
  'Pending and past invites. Email is stored lower-case. Only owner/admin can read rows (the token is a secret to hand to the invitee).';
comment on column cloud.workspace_invites.token is
  'Server-generated random secret (244 bits). The invitee passes it to cloud.accept_invite while signed in with the invited email.';

create table cloud.workspace_devices (
  workspace_id uuid not null references cloud.workspaces (id) on delete cascade,
  device_id    text not null check (char_length(device_id) between 1 and 128),
  user_id      uuid not null references auth.users (id) on delete cascade,
  device_name  text not null default '' check (char_length(device_name) <= 200),
  last_seen_at timestamptz not null default now(),
  primary key (workspace_id, device_id)
);
comment on table cloud.workspace_devices is 'Machines that joined a workspace. Written only by cloud.register_device.';

create table cloud.workspace_files (
  workspace_id   uuid not null references cloud.workspaces (id) on delete cascade,
  path           text not null constraint workspace_files_path_valid check (cloud.is_valid_path(path)),
  sha256         text not null check (sha256 ~ '^[0-9a-f]{64}$'),
  size           bigint not null check (size >= 0),
  revision       bigint not null check (revision >= 1),
  deleted        boolean not null default false,
  change_seq     bigint not null,
  updated_by     uuid references auth.users (id) on delete set null,
  updated_device text,
  updated_at     timestamptz not null default now(),
  primary key (workspace_id, path)
);
create unique index workspace_files_change_idx on cloud.workspace_files (workspace_id, change_seq);
comment on table cloud.workspace_files is
  'Latest committed state of every synced file (one row per path, tombstone rows keep deleted = true). Written only by cloud.commit_file. Published to Realtime.';
comment on column cloud.workspace_files.revision is 'Per-path counter, +1 per accepted write. The compare-and-set token.';
comment on column cloud.workspace_files.change_seq is 'Value of cloud.change_seq at the accepted write. Clients pull rows with change_seq greater than their cursor.';

-- ---------------------------------------------------------------------------------------------------------
-- Role check used by RLS and RPCs
-- ---------------------------------------------------------------------------------------------------------

create function cloud.has_role(ws uuid, min_role cloud.workspace_role)
returns boolean
language sql
stable
security definer
set search_path = ''
as $$
  select exists (
    select 1
    from cloud.workspace_members m
    join cloud.workspaces w on w.id = m.workspace_id
    where m.workspace_id = ws
      and m.user_id = (select auth.uid())
      and w.deleted_at is null
      and cloud.role_rank(m.role) >= cloud.role_rank(min_role)
  )
$$;
comment on function cloud.has_role(uuid, cloud.workspace_role) is
  'True when the caller is a member of the live workspace ws with at least min_role. Security definer so RLS policies avoid recursion.';

-- ---------------------------------------------------------------------------------------------------------
-- Row level security: members read, nobody writes directly
-- ---------------------------------------------------------------------------------------------------------

alter table cloud.workspaces        enable row level security;
alter table cloud.workspace_members enable row level security;
alter table cloud.workspace_invites enable row level security;
alter table cloud.workspace_devices enable row level security;
alter table cloud.workspace_files   enable row level security;

create policy workspaces_select on cloud.workspaces
  for select to authenticated
  using (cloud.has_role(id, 'editor'));

create policy workspace_members_select on cloud.workspace_members
  for select to authenticated
  using (cloud.has_role(workspace_id, 'editor'));

create policy workspace_invites_select on cloud.workspace_invites
  for select to authenticated
  using (cloud.has_role(workspace_id, 'admin'));

create policy workspace_devices_select on cloud.workspace_devices
  for select to authenticated
  using (cloud.has_role(workspace_id, 'editor'));

create policy workspace_files_select on cloud.workspace_files
  for select to authenticated
  using (cloud.has_role(workspace_id, 'editor'));

-- ---------------------------------------------------------------------------------------------------------
-- RPCs. Every one: security definer, search_path '', checks auth.uid() and role first.
-- Error codes: 28000 not signed in, 42501 role too low, 22023 bad argument, 55000 state conflict, P0002 missing.
-- ---------------------------------------------------------------------------------------------------------

create function cloud.create_workspace(p_name text)
returns uuid
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_uid uuid := auth.uid();
  v_id uuid;
begin
  if v_uid is null then
    raise exception 'not_authenticated' using errcode = '28000';
  end if;
  insert into cloud.workspaces (name, created_by) values (btrim(p_name), v_uid) returning id into v_id;
  insert into cloud.workspace_members (workspace_id, user_id, role) values (v_id, v_uid, 'owner');
  return v_id;
end
$$;
comment on function cloud.create_workspace(text) is 'Creates a workspace; the caller becomes its owner. Returns the workspace id.';

create function cloud.commit_file(
  p_workspace uuid,
  p_path text,
  p_base_revision bigint,
  p_sha256 text,
  p_size bigint,
  p_deleted boolean,
  p_device text
)
returns table (accepted boolean, revision bigint, change_seq bigint, current_sha256 text)
language plpgsql
security definer
set search_path = ''
as $$
#variable_conflict use_column
declare
  v_uid   uuid := auth.uid();
  v_cur   cloud.workspace_files%rowtype;
  v_found boolean;
  v_ok    boolean;
  v_rev   bigint;
  v_seq   bigint;
begin
  if v_uid is null then
    raise exception 'not_authenticated' using errcode = '28000';
  end if;
  if not cloud.has_role(p_workspace, 'editor') then
    raise exception 'forbidden' using errcode = '42501';
  end if;
  if not cloud.is_valid_path(p_path) then
    raise exception 'invalid_path' using errcode = '22023';
  end if;
  if p_sha256 is null or p_sha256 !~ '^[0-9a-f]{64}$' then
    raise exception 'invalid_sha256' using errcode = '22023';
  end if;
  if p_size is null or p_size < 0 or p_base_revision is null or p_base_revision < 0 or p_deleted is null then
    raise exception 'invalid_argument' using errcode = '22023';
  end if;
  if p_device is null or char_length(p_device) not between 1 and 128 then
    raise exception 'invalid_device' using errcode = '22023';
  end if;

  -- The blob must already be uploaded. A tombstone needs no blob.
  if not p_deleted and not exists (
    select 1 from storage.objects o
    where o.bucket_id = 'workspace-blobs' and o.name = p_workspace::text || '/' || p_sha256
  ) then
    raise exception 'blob_missing' using errcode = 'P0002';
  end if;

  -- Serialise commits per workspace so change_seq order equals commit order. A puller whose cursor passed
  -- seq N can then never miss a row that commits later with a lower seq.
  perform 1 from cloud.workspaces w where w.id = p_workspace and w.deleted_at is null for update;
  if not found then
    raise exception 'forbidden' using errcode = '42501';
  end if;

  select * into v_cur
  from cloud.workspace_files f
  where f.workspace_id = p_workspace and f.path = p_path
  for update;
  v_found := found;

  v_ok := (not v_found and p_base_revision = 0)
       or (v_found and (p_base_revision = v_cur.revision or (p_base_revision = 0 and v_cur.deleted)));

  if not v_ok then
    return query select false, coalesce(v_cur.revision, 0::bigint), coalesce(v_cur.change_seq, 0::bigint), v_cur.sha256;
    return;
  end if;

  v_rev := case when v_found then v_cur.revision + 1 else 1 end;
  v_seq := nextval('cloud.change_seq');

  if v_found then
    update cloud.workspace_files f
       set sha256 = p_sha256, size = p_size, revision = v_rev, deleted = p_deleted, change_seq = v_seq,
           updated_by = v_uid, updated_device = p_device, updated_at = now()
     where f.workspace_id = p_workspace and f.path = p_path;
  else
    insert into cloud.workspace_files
      (workspace_id, path, sha256, size, revision, deleted, change_seq, updated_by, updated_device)
    values
      (p_workspace, p_path, p_sha256, p_size, v_rev, p_deleted, v_seq, v_uid, p_device);
  end if;

  update cloud.workspaces w set updated_at = now() where w.id = p_workspace;

  return query select true, v_rev, v_seq, p_sha256;
end
$$;
comment on function cloud.commit_file(uuid, text, bigint, text, bigint, boolean, text) is
  'Compare-and-set of one file. Editor or higher. Accepted when the stored revision equals p_base_revision (0 = path absent or deleted). Accepted: revision+1 and next change_seq. Rejected: returns the stored values unchanged. Blob must exist in storage unless p_deleted.';

create function cloud.list_changes(p_workspace uuid, p_since bigint, p_limit integer)
returns setof cloud.workspace_files
language sql
stable
security invoker
set search_path = ''
as $$
  select f.*
  from cloud.workspace_files f
  where f.workspace_id = p_workspace
    and f.change_seq > coalesce(p_since, 0)
  order by f.change_seq
  limit greatest(1, least(coalesce(p_limit, 1000), 1000))
$$;
comment on function cloud.list_changes(uuid, bigint, integer) is
  'Pull page: rows with change_seq > p_since in order, 1..1000 rows. Security invoker: RLS decides what the caller sees.';

create function cloud.list_members(p_workspace uuid)
returns table (user_id uuid, email text, role cloud.workspace_role, joined_at timestamptz)
language sql
stable
security definer
set search_path = ''
as $$
  select m.user_id, u.email::text, m.role, m.joined_at
  from cloud.workspace_members m
  join auth.users u on u.id = m.user_id
  where m.workspace_id = p_workspace
    and cloud.has_role(p_workspace, 'editor')
  order by cloud.role_rank(m.role) desc, m.joined_at
$$;
comment on function cloud.list_members(uuid) is
  'Members with sign-in emails, for the members screen. Empty unless the caller is a member. Members cannot read auth.users directly.';

create function cloud.invite_member(p_workspace uuid, p_email text, p_role cloud.workspace_role)
returns uuid
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_uid   uuid := auth.uid();
  v_email text := lower(btrim(p_email));
  v_id    uuid;
begin
  if v_uid is null then
    raise exception 'not_authenticated' using errcode = '28000';
  end if;
  if not cloud.has_role(p_workspace, 'admin') then
    raise exception 'forbidden' using errcode = '42501';
  end if;
  if v_email is null or char_length(v_email) > 254 or v_email !~ '^[^@[:space:]]+@[^@[:space:]]+$' then
    raise exception 'invalid_email' using errcode = '22023';
  end if;
  if p_role is null or p_role = 'owner' then
    raise exception 'invalid_role' using errcode = '22023';
  end if;
  if exists (
    select 1
    from cloud.workspace_members m
    join auth.users u on u.id = m.user_id
    where m.workspace_id = p_workspace and lower(u.email) = v_email
  ) then
    raise exception 'already_member' using errcode = '55000';
  end if;

  update cloud.workspace_invites i set revoked_at = now()
   where i.workspace_id = p_workspace and i.email = v_email and i.accepted_at is null and i.revoked_at is null;

  insert into cloud.workspace_invites (workspace_id, email, role, invited_by)
  values (p_workspace, v_email, p_role, v_uid)
  returning id into v_id;
  return v_id;
end
$$;
comment on function cloud.invite_member(uuid, text, cloud.workspace_role) is
  'Owner/admin invites an email as admin or editor. Revokes an older pending invite for the same email. Owner can not be invited: use transfer_ownership. Read the token from cloud.workspace_invites.';

create function cloud.accept_invite(p_token text)
returns uuid
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_uid   uuid := auth.uid();
  v_email text := lower(btrim(coalesce(auth.jwt() ->> 'email', '')));
  v_inv   cloud.workspace_invites%rowtype;
begin
  if v_uid is null then
    raise exception 'not_authenticated' using errcode = '28000';
  end if;

  select * into v_inv from cloud.workspace_invites i where i.token = p_token for update;

  -- One generic error for every failure, so a caller learns nothing about a token it does not own.
  if not found
     or v_email = ''
     or v_inv.email <> v_email
     or v_inv.accepted_at is not null
     or v_inv.revoked_at is not null
     or v_inv.expires_at <= now()
     or not exists (select 1 from cloud.workspaces w where w.id = v_inv.workspace_id and w.deleted_at is null)
  then
    raise exception 'invite_invalid' using errcode = '22023';
  end if;

  insert into cloud.workspace_members (workspace_id, user_id, role)
  values (v_inv.workspace_id, v_uid, v_inv.role)
  on conflict (workspace_id, user_id) do nothing;

  update cloud.workspace_invites i set accepted_at = now() where i.id = v_inv.id;
  return v_inv.workspace_id;
end
$$;
comment on function cloud.accept_invite(text) is
  'Signed-in invitee joins with the invite token. The JWT email must match the invited email; the invite must be pending and unexpired. Returns the workspace id. An existing member keeps their current role.';

create function cloud.set_member_role(p_workspace uuid, p_user uuid, p_role cloud.workspace_role)
returns void
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_uid  uuid := auth.uid();
  v_role cloud.workspace_role;
begin
  if v_uid is null then
    raise exception 'not_authenticated' using errcode = '28000';
  end if;
  if not cloud.has_role(p_workspace, 'admin') then
    raise exception 'forbidden' using errcode = '42501';
  end if;
  if p_role is null or p_role = 'owner' then
    raise exception 'invalid_role' using errcode = '22023';
  end if;

  select m.role into v_role from cloud.workspace_members m
   where m.workspace_id = p_workspace and m.user_id = p_user for update;
  if not found then
    raise exception 'not_a_member' using errcode = 'P0002';
  end if;
  if v_role = 'owner' then
    raise exception 'owner_role_fixed' using errcode = '55000';
  end if;

  update cloud.workspace_members m set role = p_role where m.workspace_id = p_workspace and m.user_id = p_user;
  update cloud.workspaces w set updated_at = now() where w.id = p_workspace;
end
$$;
comment on function cloud.set_member_role(uuid, uuid, cloud.workspace_role) is
  'Owner/admin sets another member to admin or editor. The owner role never changes here: use transfer_ownership.';

create function cloud.remove_member(p_workspace uuid, p_user uuid)
returns void
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_uid  uuid := auth.uid();
  v_role cloud.workspace_role;
begin
  if v_uid is null then
    raise exception 'not_authenticated' using errcode = '28000';
  end if;
  if not cloud.has_role(p_workspace, 'admin') then
    raise exception 'forbidden' using errcode = '42501';
  end if;

  select m.role into v_role from cloud.workspace_members m
   where m.workspace_id = p_workspace and m.user_id = p_user for update;
  if not found then
    raise exception 'not_a_member' using errcode = 'P0002';
  end if;
  if v_role = 'owner' then
    raise exception 'owner_cannot_be_removed' using errcode = '55000';
  end if;

  delete from cloud.workspace_devices d where d.workspace_id = p_workspace and d.user_id = p_user;
  delete from cloud.workspace_members m where m.workspace_id = p_workspace and m.user_id = p_user;
  update cloud.workspaces w set updated_at = now() where w.id = p_workspace;
end
$$;
comment on function cloud.remove_member(uuid, uuid) is 'Owner/admin removes a non-owner member and that member''s devices.';

create function cloud.leave_workspace(p_workspace uuid)
returns void
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_uid  uuid := auth.uid();
  v_role cloud.workspace_role;
begin
  if v_uid is null then
    raise exception 'not_authenticated' using errcode = '28000';
  end if;
  if not cloud.has_role(p_workspace, 'editor') then
    raise exception 'forbidden' using errcode = '42501';
  end if;

  select m.role into v_role from cloud.workspace_members m
   where m.workspace_id = p_workspace and m.user_id = v_uid for update;
  if v_role = 'owner' then
    raise exception 'owner_cannot_leave' using errcode = '55000';
  end if;

  delete from cloud.workspace_devices d where d.workspace_id = p_workspace and d.user_id = v_uid;
  delete from cloud.workspace_members m where m.workspace_id = p_workspace and m.user_id = v_uid;
end
$$;
comment on function cloud.leave_workspace(uuid) is 'A non-owner member leaves. The owner must transfer ownership or delete the workspace first.';

create function cloud.transfer_ownership(p_workspace uuid, p_new_owner uuid)
returns void
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_uid uuid := auth.uid();
begin
  if v_uid is null then
    raise exception 'not_authenticated' using errcode = '28000';
  end if;
  if not cloud.has_role(p_workspace, 'owner') then
    raise exception 'forbidden' using errcode = '42501';
  end if;
  if p_new_owner is null or p_new_owner = v_uid then
    raise exception 'invalid_new_owner' using errcode = '22023';
  end if;
  if not exists (
    select 1 from cloud.workspace_members m where m.workspace_id = p_workspace and m.user_id = p_new_owner
  ) then
    raise exception 'not_a_member' using errcode = 'P0002';
  end if;

  -- Demote first: the partial unique index allows one owner at a time.
  update cloud.workspace_members m set role = 'admin' where m.workspace_id = p_workspace and m.user_id = v_uid;
  update cloud.workspace_members m set role = 'owner' where m.workspace_id = p_workspace and m.user_id = p_new_owner;
  update cloud.workspaces w set updated_at = now() where w.id = p_workspace;
end
$$;
comment on function cloud.transfer_ownership(uuid, uuid) is 'Owner hands ownership to an existing member and becomes admin. Keeps exactly one owner.';

create function cloud.delete_workspace(p_workspace uuid)
returns void
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_uid uuid := auth.uid();
begin
  if v_uid is null then
    raise exception 'not_authenticated' using errcode = '28000';
  end if;
  if not cloud.has_role(p_workspace, 'admin') then
    raise exception 'forbidden' using errcode = '42501';
  end if;
  update cloud.workspaces w set deleted_at = now(), updated_at = now() where w.id = p_workspace;
end
$$;
comment on function cloud.delete_workspace(uuid) is
  'Owner/admin soft-deletes the workspace. It becomes invisible to every client. Blob and row cleanup is a separate maintenance job.';

create function cloud.register_device(p_workspace uuid, p_device_id text, p_device_name text)
returns void
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_uid uuid := auth.uid();
begin
  if v_uid is null then
    raise exception 'not_authenticated' using errcode = '28000';
  end if;
  if not cloud.has_role(p_workspace, 'editor') then
    raise exception 'forbidden' using errcode = '42501';
  end if;
  if p_device_id is null or char_length(p_device_id) not between 1 and 128
     or char_length(coalesce(p_device_name, '')) > 200 then
    raise exception 'invalid_device' using errcode = '22023';
  end if;

  insert into cloud.workspace_devices as d (workspace_id, device_id, user_id, device_name, last_seen_at)
  values (p_workspace, p_device_id, v_uid, coalesce(p_device_name, ''), now())
  on conflict (workspace_id, device_id) do update
    set device_name = excluded.device_name, last_seen_at = now()
    where d.user_id = v_uid;
  if not found then
    raise exception 'device_owned_by_other_user' using errcode = '42501';
  end if;
end
$$;
comment on function cloud.register_device(uuid, text, text) is
  'Upserts the caller''s device row and refreshes last_seen_at. A device id owned by another user is refused.';

-- ---------------------------------------------------------------------------------------------------------
-- Storage: private bucket, content-addressed immutable objects "<workspace_id>/<sha256>"
-- ---------------------------------------------------------------------------------------------------------

-- 5 GiB per object. Hosted projects cap this by the project-wide storage limit (Settings > Storage); raise
-- that to 5 GiB or more first (paid plan). Standard upload tops out at 5 GB; larger files need resumable upload.
insert into storage.buckets (id, name, public, file_size_limit, allowed_mime_types)
values ('workspace-blobs', 'workspace-blobs', false, 5368709120, null)
on conflict (id) do update
  set public = false, file_size_limit = excluded.file_size_limit, allowed_mime_types = null;

create policy workspace_blobs_select on storage.objects
  for select to authenticated
  using (bucket_id = 'workspace-blobs' and cloud.has_role(cloud.blob_workspace(name), 'editor'));

create policy workspace_blobs_insert on storage.objects
  for insert to authenticated
  with check (bucket_id = 'workspace-blobs' and cloud.has_role(cloud.blob_workspace(name), 'editor'));

create policy workspace_blobs_delete on storage.objects
  for delete to authenticated
  using (bucket_id = 'workspace-blobs' and cloud.has_role(cloud.blob_workspace(name), 'admin'));
-- No update policy: objects are immutable. Upload of an existing hash fails with a duplicate error; clients treat that as success.

-- ---------------------------------------------------------------------------------------------------------
-- Realtime: members receive file changes (RLS applies to postgres_changes)
-- ---------------------------------------------------------------------------------------------------------

do $$
begin
  if not exists (
    select 1 from pg_publication_tables
    where pubname = 'supabase_realtime' and schemaname = 'cloud' and tablename = 'workspace_files'
  ) then
    alter publication supabase_realtime add table cloud.workspace_files;
  end if;
end
$$;

-- ---------------------------------------------------------------------------------------------------------
-- Grants: authenticated only. Revoke first, then grant the minimum.
-- ---------------------------------------------------------------------------------------------------------

revoke all on schema cloud from public, anon;
revoke all on all tables    in schema cloud from public, anon, authenticated;
revoke all on all sequences in schema cloud from public, anon, authenticated;
revoke all on all functions in schema cloud from public, anon, authenticated;

grant usage on schema cloud to authenticated;
grant usage on type cloud.workspace_role to authenticated;

grant select on cloud.workspaces, cloud.workspace_members, cloud.workspace_invites,
                cloud.workspace_devices, cloud.workspace_files
  to authenticated;

-- Helpers that RLS policies call run as the caller, so they need execute.
grant execute on function
  cloud.role_rank(cloud.workspace_role),
  cloud.is_valid_path(text),
  cloud.blob_workspace(text),
  cloud.has_role(uuid, cloud.workspace_role)
  to authenticated;

grant execute on function
  cloud.create_workspace(text),
  cloud.commit_file(uuid, text, bigint, text, bigint, boolean, text),
  cloud.list_changes(uuid, bigint, integer),
  cloud.list_members(uuid),
  cloud.invite_member(uuid, text, cloud.workspace_role),
  cloud.accept_invite(text),
  cloud.set_member_role(uuid, uuid, cloud.workspace_role),
  cloud.remove_member(uuid, uuid),
  cloud.leave_workspace(uuid),
  cloud.transfer_ownership(uuid, uuid),
  cloud.delete_workspace(uuid),
  cloud.register_device(uuid, text, text)
  to authenticated;
