-- Outside accounts, review fixes (decision 367). Not released yet, so no value exists that needs another form.
--   outside_accounts.generation    counts the connects of this person at this provider: a refresh that began under one connect can never overwrite or flip the next one (it is conditional on the generation it read).
--   outside_revoke_queue.account_label  the label of the account the token belonged to: a late revoke is dropped when a live connection of the same account exists (a provider revokes by GRANT and would end the new grant too).
--   outside_revoke_queue.purpose   what the sealed token is ('refresh', 'access' as copied from an account, 'revoke' as queued by the server): the purpose is part of what the SecretBox binds the value to.
alter table outside_accounts add column generation int not null default 0;
alter table outside_revoke_queue add column account_label text;
alter table outside_revoke_queue add column purpose text not null default 'revoke' check (purpose in ('refresh', 'access', 'revoke'));

create or replace function outside_person_deleted() returns trigger language plpgsql as $$
begin
  insert into outside_revoke_queue (user_id, provider, token_sealed, purpose, account_label)
  select user_id, provider, coalesce(refresh_sealed, access_sealed), case when refresh_sealed is not null then 'refresh' else 'access' end, account_label
    from outside_accounts where user_id = old.id and coalesce(refresh_sealed, access_sealed) is not null;
  return old;
end $$;
