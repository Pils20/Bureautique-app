-- =====================================================================
--  « Ma classe » v4 de BlopbLauncher : cartes à collectionner (boosters) et bonus « lignes de code ».
--  À coller UNE fois dans Supabase (après class.sql, class_v2.sql et class_v3.sql) :
--  SQL Editor → New query → Run (« Run and enable RLS » si Supabase le propose). Relançable sans risque.
--
--  Cartes : 20 cartes classiques (c01 … c20) et leur version dorée (g01 … g20).
--  Un booster = 3 cartes tirées PAR LE SERVEUR : 2 classiques puis 1 dorée (toujours la dernière).
--  Bonus code : +5 points par tranche de 10 lignes, au plus 10 points par minute et 100 par jour.
-- =====================================================================

-- ---------------------------------------------------------------------
--  Cartes
-- ---------------------------------------------------------------------
create table if not exists public.user_cards (
  user_id  uuid not null references public.profiles(id) on delete cascade,
  card     text not null check (card ~ '^[cg](0[1-9]|1[0-9]|20)$'),
  count    integer not null default 0,
  primary key (user_id, card)
);

alter table public.user_cards enable row level security;
drop policy if exists "mes cartes" on public.user_cards;
create policy "mes cartes" on public.user_cards for select to authenticated using (user_id = public.me());
revoke all on public.user_cards from anon, authenticated;
grant select on public.user_cards to authenticated;

insert into public.app_settings (key, value) values ('booster_price', '100'::jsonb)
on conflict (key) do nothing;

-- Ouvre un booster : renvoie { "cards": ["c07","c13","g02"], "points": 340 }.
create or replace function public.open_booster()
returns jsonb language plpgsql security definer set search_path = public as $$
declare
  mine uuid := public.me();
  price integer := coalesce((select (value #>> '{}')::integer from public.app_settings where key = 'booster_price'), 100);
  pts integer;
  drawn text[] := '{}';
  c text;
  i integer;
begin
  if auth.uid() is null then raise exception 'non connecte'; end if;
  select points into pts from public.profiles where id = mine for update;
  if pts is null then raise exception 'profil introuvable'; end if;
  if pts < price then raise exception 'pas assez de points'; end if;

  for i in 1..3 loop
    c := (case when i = 3 then 'g' else 'c' end) || lpad((1 + get_byte(extensions.gen_random_bytes(1), 0) % 20)::text, 2, '0');
    drawn := array_append(drawn, c);
    insert into public.user_cards (user_id, card, count) values (mine, c, 1)
    on conflict (user_id, card) do update set count = public.user_cards.count + 1;
  end loop;

  update public.profiles set points = points - price where id = mine;
  return jsonb_build_object('cards', to_jsonb(drawn), 'points', pts - price);
end $$;

revoke all on function public.open_booster() from public;
grant execute on function public.open_booster() to authenticated;

-- ---------------------------------------------------------------------
--  Bonus « lignes de code »
-- ---------------------------------------------------------------------
create table if not exists public.code_bonus_days (
  user_id     uuid not null references public.profiles(id) on delete cascade,
  day         date not null,
  points      integer not null default 0,
  lines       integer not null default 0,
  last_claim  timestamptz,
  primary key (user_id, day)
);

alter table public.code_bonus_days enable row level security;
drop policy if exists "mes bonus" on public.code_bonus_days;
create policy "mes bonus" on public.code_bonus_days for select to authenticated using (user_id = public.me());
revoke all on public.code_bonus_days from anon, authenticated;
grant select on public.code_bonus_days to authenticated;

-- Le launcher annonce des lignes de code ajoutées (C# sans erreur de syntaxe). Renvoie les points gagnés.
create or replace function public.claim_code_bonus(p_lines integer)
returns integer language plpgsql security definer set search_path = public as $$
declare
  mine uuid := public.me();
  d public.code_bonus_days%rowtype;
  lines integer := least(greatest(coalesce(p_lines, 0), 0), 20);
  gain integer;
begin
  if auth.uid() is null then raise exception 'non connecte'; end if;
  if not exists (select 1 from public.profiles where id = mine) then return 0; end if;
  gain := (lines / 10) * 5;
  if gain = 0 then return 0; end if;

  select * into d from public.code_bonus_days where user_id = mine and day = current_date for update;
  if found and d.last_claim > now() - interval '50 seconds' then return 0; end if;
  gain := least(gain, 100 - coalesce(d.points, 0));
  if gain <= 0 then return 0; end if;

  insert into public.code_bonus_days (user_id, day, points, lines, last_claim) values (mine, current_date, gain, lines, now())
  on conflict (user_id, day) do update
    set points = public.code_bonus_days.points + excluded.points,
        lines = public.code_bonus_days.lines + excluded.lines,
        last_claim = now();
  update public.profiles set points = points + gain where id = mine;
  return gain;
end $$;

revoke all on function public.claim_code_bonus(integer) from public;
grant execute on function public.claim_code_bonus(integer) to authenticated;
