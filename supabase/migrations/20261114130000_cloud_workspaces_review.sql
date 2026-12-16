-- Review follow-up to 20261114120000_cloud_workspaces.sql.
-- 1. Case-insensitive path uniqueness. 2. Stricter is_valid_path (Windows-safe names).
-- 3. cloud.list_workspaces. 4. Invite tokens stay admin-only (no change needed; covered by tests).

-- 1. Unique per workspace ignoring case. commit_file refuses a case-only variant (path_case_collision).
create unique index workspace_files_path_ci on cloud.workspace_files (workspace_id, lower(path));

-- 2. Reject ":", segments ending in "." or space, and Windows reserved device names (with or without extension).
create or replace function cloud.is_valid_path(p text)
returns boolean
language sql
immutable
set search_path = ''
as $$
  select p is not null
    and char_length(p) between 1 and 1024
    and p !~ '^/'
    and p !~ '/$'
    and position(chr(92) in p) = 0
    and p !~ '//'
    and p !~ '(^|/)\.{1,2}(/|$)'
    and p !~ '[[:cntrl:]]'
    and p !~ ':'                                                         -- drive letters, streams
    and p !~ '[. ](/|$)'                                                 -- Windows strips a trailing dot or space
    and p !~* '(^|/)(con|prn|aux|nul|com[1-9]|lpt[1-9])(\.[^/]*)?(/|$)'  -- reserved device names
    and p !~* '^MachineState(/|$)'
    and p !~* '^\.cloud-trash(/|$)'
$$;
comment on function cloud.is_valid_path(text) is
  'True when p is a legal, Windows-safe sync path: relative, forward slashes, no dot segments, no colon, no trailing dot or space in a segment, no reserved device names, not under MachineState/ or .cloud-trash/.';

-- 1 (cont). commit_file with the case-collision refusal. Grants from the first migration stay.
create or replace function cloud.commit_file(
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

  -- Windows folders are case-insensitive: refuse a path that differs from an existing row only by case.
  if exists (
    select 1 from cloud.workspace_files f
    where f.workspace_id = p_workspace and lower(f.path) = lower(p_path) and f.path <> p_path
  ) then
    raise exception 'path_case_collision' using errcode = '22023';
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

-- 3. Workspace list for the picker.
create function cloud.list_workspaces()
returns table (id uuid, name text, role cloud.workspace_role, updated_at timestamptz, size_bytes bigint, device_count integer)
language sql
stable
security definer
set search_path = ''
as $$
  select w.id, w.name, m.role, w.updated_at,
         coalesce((select sum(f.size) from cloud.workspace_files f where f.workspace_id = w.id and not f.deleted), 0)::bigint,
         (select count(*) from cloud.workspace_devices d where d.workspace_id = w.id)::integer
  from cloud.workspaces w
  join cloud.workspace_members m on m.workspace_id = w.id
  where m.user_id = (select auth.uid()) and w.deleted_at is null
  order by w.name, w.id
$$;
comment on function cloud.list_workspaces() is
  'The caller''s live workspaces with their role, live byte total (non-deleted files) and device count.';

revoke all on function cloud.list_workspaces() from public, anon;
grant execute on function cloud.list_workspaces() to authenticated;
