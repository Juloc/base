-- Share links for ONE file an app reaches by place and path (decisions 685 and 687, FILE-07): the file is not a row of the base, the app opens it (IPathFiles). The token is shown once and only its SHA-256 is stored: no row, history line or log holds it (FILE-04).
-- A link belongs to the person who made it (user_id); it dies with them (on delete cascade), when they can no longer read the file (the public door reads it AS them), when the app removes or replaces the path (it calls PathLinks.EndUnderAsync) and when the file is not the one it was:
-- size and modified_at are the file's at creation, and the public door refuses a link whose file differs (an edit, or any change outside the app). place_id and path are the app's, no foreign key on purpose (the file is not a row); they are checked by PathRules before they are stored.
-- downloads counts the requests of the bytes. Links that ran out more than a week ago are removed when the same person makes a new one.
create table path_links (
  id          uuid primary key,
  user_id     uuid not null references users (id) on delete cascade,
  place_id    text not null check (char_length(place_id) between 1 and 64),
  path        text not null check (char_length(path) between 2 and 4096),
  token_hash  bytea not null unique,
  created_at  timestamptz not null,
  expires_at  timestamptz not null,
  downloads   integer not null default 0,
  size        bigint not null check (size >= 0),
  modified_at timestamptz not null
);
-- no index holds the path itself: a path may have 4096 characters and an index row of a btree is limited to about 2700 bytes; a person has a few links, a place a few more, and the path is compared on the rows that remain
create index path_links_by_person on path_links (user_id, place_id);
create index path_links_by_place on path_links (place_id);
