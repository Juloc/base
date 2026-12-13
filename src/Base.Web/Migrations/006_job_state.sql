-- The state of the timed jobs (decision 625): one row per job, written by the one runner of the app. A job is data: its name, when it last ran, when it is due next and how often in a row it failed.
--   next_run_at  when the job is due next (a job seen for the first time has no row and is due at once)
--   failures     failures in a row (0 after a success); the back-off of the next try grows with it
--   error_code   a code (runner.job_failed), never what the exception said: the exception is in the log
create table base_job_state (
  name        text primary key check (char_length(name) between 1 and 80),
  last_run_at timestamptz,
  next_run_at timestamptz not null,
  failures    int not null default 0 check (failures >= 0),
  error_code  text check (char_length(error_code) <= 60)
);
