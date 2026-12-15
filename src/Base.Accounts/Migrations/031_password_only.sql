-- A person without an authenticator (BaseAppOptions.PasswordOnly, decision 767): users.no_totp is true while the person has set none up (an invitation or an import of an app that signs in with a password alone does not force one).
-- totp_confirmed stays true for such a person (it means "can sign in here"); the key in totp_secret is a placeholder nobody knows, and no code or recovery code is ever asked for it. Adding an authenticator in the account sets the column back to false.
alter table users add column no_totp boolean not null default false;
