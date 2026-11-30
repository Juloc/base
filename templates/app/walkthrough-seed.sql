-- Rows for the walkthrough (base/tools/walkthrough.sh): run once in its throwaway database, after the test account exists.
-- Made-up data only (SEC-06). Replace it together with the example feature, so every list and table is walked with rows in it.
insert into items (id, user_id, title, note, done, created_at, updated_at)
select ('00000000-0000-7000-8000-0000000000' || lpad(n::text, 2, '0'))::uuid, u.id,
       (array['Water the plants', 'Call the plumber about the kitchen tap', 'Renew the library card', 'Book the train to the coast',
              'A long title that has to wrap on a phone because it says rather more than a title usually does'])[1 + n % 5],
       case when n % 3 = 0 then 'A note with a few words, so the detail page has something to show.' else '' end,
       n % 4 = 0, now() - make_interval(hours => n * 7), now() - make_interval(hours => n * 5)
from generate_series(1, 14) as n, (select id from users order by created_at limit 1) as u;
