-- Deleting an auth user must not be blocked by a workspace they created. created_by is history only; ownership lives in
-- cloud.workspace_members (one owner per live workspace), so the creator reference becomes null when the user is deleted.

alter table cloud.workspaces alter column created_by drop not null;

alter table cloud.workspaces drop constraint workspaces_created_by_fkey;
alter table cloud.workspaces
  add constraint workspaces_created_by_fkey
  foreign key (created_by) references auth.users (id) on delete set null;

comment on column cloud.workspaces.created_by is
  'Creator, for history only. Null after that user is deleted. Ownership is the owner row in cloud.workspace_members.';
