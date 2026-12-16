-- Owner/admin revokes a pending invite. Closes C721 (a): workspace_invites has no client write grant, so revocation needs an RPC.

create function cloud.revoke_invite(p_invite uuid)
returns void
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_uid uuid := auth.uid();
  v_ws  uuid;
begin
  if v_uid is null then
    raise exception 'not_authenticated' using errcode = '28000';
  end if;

  select i.workspace_id into v_ws
    from cloud.workspace_invites i
   where i.id = p_invite
     for update;
  if v_ws is null then
    raise exception 'invite_not_found' using errcode = 'P0002';
  end if;
  if not cloud.has_role(v_ws, 'admin') then
    raise exception 'forbidden' using errcode = '42501';
  end if;

  update cloud.workspace_invites i
     set revoked_at = now()
   where i.id = p_invite and i.accepted_at is null and i.revoked_at is null;
  if not found then
    raise exception 'invite_closed' using errcode = '55000';
  end if;
end
$$;
comment on function cloud.revoke_invite(uuid) is
  'Owner/admin revokes a pending invite. P0002 if the invite does not exist; 55000 if it was already accepted or revoked.';

revoke all on function cloud.revoke_invite(uuid) from public, anon;
grant execute on function cloud.revoke_invite(uuid) to authenticated;
