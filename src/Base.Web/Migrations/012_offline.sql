-- The offline sets (decision 908): an action a device queued runs once. The row of a number is written inside the transaction of the action itself, so a number that was applied can never be applied again, and a repeat gets
-- the first answer. declared is the version of the row the action was made on and resulting the version after it, both only for an action that changed the row from what its person saw: with them an earlier action of the same
-- device does not count as somebody else's change. Kept 30 days.
create table offline_actions (
  user_id   uuid not null references users (id) on delete cascade,
  id        uuid not null,
  set_name  text not null check (char_length(set_name) <= 30),
  device    uuid not null,
  row_id    text check (char_length(row_id) <= 200),
  declared  text check (char_length(declared) <= 100),
  resulting text check (char_length(resulting) <= 100),
  state     text not null check (state in ('done', 'already', 'dropped')),
  code      text check (char_length(code) <= 40),
  received  timestamptz not null,
  primary key (user_id, id)
);
create index offline_actions_received on offline_actions (received);
create index offline_actions_link on offline_actions (user_id, device, set_name, row_id);

-- Who last read on a device: a person who was blocked or deleted has no session any more, so this is how their device is told that the copy must go. The device id is random and known only to that device; a deleted
-- person leaves the row with no user. Kept 60 days.
create table offline_devices (
  device  uuid primary key,
  user_id uuid references users (id) on delete set null,
  seen    timestamptz not null
);
create index offline_devices_user on offline_devices (user_id, seen);
