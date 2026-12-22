-- Groups of people (a household), decision 906. The names are prefixed (person_) because an app may own a table named groups or shares of its own.
-- outside_id is for a group that comes from the hub later; a group made here has none.
create table person_groups (
  id          uuid primary key,
  name        text not null check (length(name) between 1 and 60),
  outside_id  text,
  created_at  timestamptz not null,
  updated_at  timestamptz not null,
  created_by  uuid references users (id) on delete set null,
  updated_by  uuid references users (id) on delete set null
);

create table person_group_members (
  group_id    uuid not null references person_groups (id) on delete cascade,
  user_id     uuid not null references users (id) on delete cascade,
  created_at  timestamptz not null,
  updated_at  timestamptz not null,
  created_by  uuid references users (id) on delete set null,
  updated_by  uuid references users (id) on delete set null,
  primary key (group_id, user_id)
);
create index person_group_members_user on person_group_members (user_id, group_id);

-- The ONE place that says who is in whose own group: two different ACTIVE people with at least one group in common (a pair comes once per common group,
-- so ask with exists). The directory, the refusal of a share and every access through a share ask this view.
create view person_peers as
  select a.user_id as person_id, b.user_id as peer_id
  from person_group_members a
  join person_group_members b on b.group_id = a.group_id and b.user_id <> a.user_id
  join users p on p.id = a.user_id and p.state = 'active'
  join users q on q.id = b.user_id and q.state = 'active';
