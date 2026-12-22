-- The second person of the offline flows: the same throwaway password as the account the flow runner made (the hash of that run is copied, so no password stands in a file).
insert into users (id, name, password_hash, totp_secret, totp_confirmed, roles, no_totp)
select '00000000-0000-7000-8000-0000000000b2', 'second', password_hash, totp_secret, totp_confirmed, '{member}', no_totp from users where name = 'walker';
