-- The AI through the hub (AI-01): what each person asked, counted per day BEFORE the call, so a person's daily limit and the cap for everybody hold.
-- The table is called ai_calls, not ai_usage: an app that had its own AI client (calendar, its migration 008) already has a table ai_usage.
create table ai_calls (
  user_id  uuid not null references users (id) on delete cascade,
  day      date not null,
  calls    int not null default 0,
  primary key (user_id, day)
);
create index ai_calls_day on ai_calls (day);
