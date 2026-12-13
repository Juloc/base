-- The leased job queue (decision 626): work that must happen once, outside a request, and survive a restart. A job is put here IN THE TRANSACTION of the write that caused it (JobQueue.EnqueueAsync), so a job exists exactly when that write exists.
--   kind         which handler takes it (AddJobHandler); key: what the job is about, so a second job for the same thing is not made while one is live (one live job per kind and key)
--   person_id    the person the handler runs its services as (null: as the system); the job goes with the person
--   payload      what the handler needs, as json; never written to a log
--   state        queued (waiting for run_at), running (a worker holds the lease), done, failed (no attempts left, or the lease ran out on the last one)
--   attempts     how many times a worker took it, an expired lease counts: the worker that died used one
--   lease        a fresh uuid of the worker that took it; every write of that worker is fenced by it (JobLease.FenceAsync); lease_until is when the lease runs out unless it is renewed
--   error_code   a code (job.failed, job.lease_lost or the handler's own), never what an exception said
create table base_jobs (
  id           uuid primary key,
  kind         text not null check (char_length(kind) between 1 and 60),
  key          text not null check (char_length(key) between 1 and 200),
  person_id    uuid references users (id) on delete cascade,
  payload      jsonb not null default '{}',
  state        text not null default 'queued' check (state in ('queued', 'running', 'done', 'failed')),
  attempts     int not null default 0 check (attempts >= 0),
  max_attempts int not null check (max_attempts >= 1),
  run_at       timestamptz not null,
  lease        uuid,
  lease_until  timestamptz,
  error_code   text check (char_length(error_code) <= 60),
  created_at   timestamptz not null,
  updated_at   timestamptz not null
);
create unique index base_jobs_one_live on base_jobs (kind, key) where state in ('queued', 'running');
create index base_jobs_take on base_jobs (kind, run_at) where state in ('queued', 'running');
create index base_jobs_done on base_jobs (updated_at) where state = 'done';
