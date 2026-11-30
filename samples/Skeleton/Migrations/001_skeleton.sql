-- The skeleton's two tables. The session row stands in for the accounts of step 3: no password, no real person.
create table sk_sessions (
  token_hash bytea primary key,
  user_id    uuid not null,
  name       text not null,
  role       text not null,
  language   text not null
);

create table sk_items (
  id          uuid primary key,
  user_id     uuid not null,
  title       text not null,
  note        text not null default '',
  done        boolean not null default false,
  created_at  timestamptz not null default now()
);
-- the list reads the newest first along this index, by cursor
create index sk_items_user_idx on sk_items (user_id, id desc);
