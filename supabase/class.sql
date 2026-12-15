-- =====================================================================
--  « Ma classe » de BlopbLauncher : profils, temps de travail, points, boutique.
--  À coller UNE fois dans Supabase : SQL Editor → New query → Run.
--  Avant : Authentication → Sign In / Providers → activer « Allow anonymous sign-ins ».
--
--  Sécurité :
--  - chaque launcher a son propre compte anonyme : on ne peut modifier QUE son profil ;
--  - les points et le temps de travail ne sont jamais écrits par le launcher : seul le serveur
--    les ajoute (60 s max par minute réelle, 14 h max par jour) ;
--  - on ne voit que les gens qui ont le même code de classe ;
--  - « mode discret » : les autres ne voient ni le statut en ligne ni la dernière connexion.
-- =====================================================================

create table if not exists public.profiles (
  id             uuid primary key references auth.users(id) on delete cascade,
  class_code     text not null check (class_code ~ '^[A-Z0-9-]{3,24}$'),
  name           text not null check (char_length(btrim(name)) between 2 and 20),
  avatar         jsonb not null default '{}'::jsonb,
  stats          jsonb not null default '{}'::jsonb,
  discreet       boolean not null default false,
  points         integer not null default 0,
  total_seconds  integer not null default 0,
  owned          text[] not null default '{}',
  working        boolean not null default false,
  last_seen      timestamptz not null default now(),
  online_since   timestamptz not null default now(),
  last_credit    timestamptz,
  created_at     timestamptz not null default now()
);

create table if not exists public.work_days (
  user_id  uuid not null references public.profiles(id) on delete cascade,
  day      date not null,
  seconds  integer not null default 0,
  primary key (user_id, day)
);

create table if not exists public.shop_items (
  item   text primary key,
  name   text not null,
  slot   text not null,
  price  integer not null check (price >= 0)
);

alter table public.profiles   enable row level security;
alter table public.work_days  enable row level security;
alter table public.shop_items enable row level security;

-- Son propre profil : lire, créer, modifier (seulement le pseudo, la classe, le perso, les records, le mode discret).
drop policy if exists "mon profil" on public.profiles;
create policy "mon profil" on public.profiles for select to authenticated using (id = auth.uid());
drop policy if exists "creer mon profil" on public.profiles;
create policy "creer mon profil" on public.profiles for insert to authenticated with check (id = auth.uid());
drop policy if exists "modifier mon profil" on public.profiles;
create policy "modifier mon profil" on public.profiles for update to authenticated using (id = auth.uid()) with check (id = auth.uid());

revoke all on public.profiles from anon, authenticated;
grant select on public.profiles to authenticated;
grant insert (id, class_code, name, avatar, stats, discreet) on public.profiles to authenticated;
grant update (class_code, name, avatar, stats, discreet) on public.profiles to authenticated;

drop policy if exists "mes journees" on public.work_days;
create policy "mes journees" on public.work_days for select to authenticated using (user_id = auth.uid());
revoke all on public.work_days from anon, authenticated;
grant select on public.work_days to authenticated;

drop policy if exists "boutique visible" on public.shop_items;
create policy "boutique visible" on public.shop_items for select to anon, authenticated using (true);
revoke all on public.shop_items from anon, authenticated;
grant select on public.shop_items to anon, authenticated;

-- Signe de vie du launcher (toutes les 60 s) : en ligne, en train de travailler, et 1 minute de travail créditée au plus.
create or replace function public.heartbeat(p_working boolean)
returns void language plpgsql security definer set search_path = public as $$
declare
  me uuid := auth.uid();
  p public.profiles%rowtype;
  today_secs integer;
  gain integer := 0;
begin
  if me is null then raise exception 'non connecte'; end if;
  select * into p from public.profiles where id = me for update;
  if not found then return; end if;

  if p.last_seen < now() - interval '3 minutes' then
    update public.profiles set online_since = now() where id = me;   -- nouvelle connexion
  end if;

  if p_working and (p.last_credit is null or p.last_credit <= now() - interval '55 seconds') then
    select seconds into today_secs from public.work_days where user_id = me and day = current_date;
    if coalesce(today_secs, 0) < 14 * 3600 then gain := 60; end if;
  end if;

  update public.profiles
     set last_seen = now(), working = p_working,
         total_seconds = total_seconds + gain, points = points + gain / 60,
         last_credit = case when gain > 0 then now() else last_credit end
   where id = me;

  if gain > 0 then
    insert into public.work_days (user_id, day, seconds) values (me, current_date, gain)
    on conflict (user_id, day) do update set seconds = public.work_days.seconds + excluded.seconds;
  end if;
end $$;

-- Achat d'un objet de la boutique (vérifié par le serveur : prix, points, déjà possédé).
create or replace function public.buy_item(p_item text)
returns integer language plpgsql security definer set search_path = public as $$
declare
  me uuid := auth.uid();
  item_price integer;
  pts integer;
  own text[];
begin
  if me is null then raise exception 'non connecte'; end if;
  select price into item_price from public.shop_items where item = p_item;
  if item_price is null then raise exception 'objet inconnu'; end if;
  select points, owned into pts, own from public.profiles where id = me for update;
  if pts is null then raise exception 'profil introuvable'; end if;
  if p_item = any(own) then return pts; end if;
  if pts < item_price then raise exception 'pas assez de points'; end if;
  update public.profiles set points = points - item_price, owned = array_append(owned, p_item) where id = me;
  return pts - item_price;
end $$;

revoke all on function public.heartbeat(boolean) from public;
revoke all on function public.buy_item(text) from public;
grant execute on function public.heartbeat(boolean) to authenticated;
grant execute on function public.buy_item(text) to authenticated;

-- Les membres de MA classe (même code), avec le mode discret respecté.
create or replace view public.class_members as
select p.id, p.name, p.avatar, p.stats, p.points, p.total_seconds, p.created_at, p.discreet,
       case when p.discreet and p.id <> auth.uid() then null else p.last_seen end    as last_seen,
       case when p.discreet and p.id <> auth.uid() then null else p.online_since end as online_since,
       case when p.discreet and p.id <> auth.uid() then null else p.working end      as working,
       coalesce((select sum(w.seconds) from public.work_days w where w.user_id = p.id and w.day > current_date - 7), 0)::integer as week_seconds,
       coalesce((select w.seconds from public.work_days w where w.user_id = p.id and w.day = current_date), 0)::integer as today_seconds
  from public.profiles p
 where p.class_code = (select me.class_code from public.profiles me where me.id = auth.uid());

revoke all on public.class_members from anon, authenticated;
grant select on public.class_members to authenticated;

-- La boutique (1 point = 1 minute de travail).
insert into public.shop_items (item, name, slot, price) values
  ('hat_cap',        'Casquette',            'hat',    60),
  ('hat_beanie',     'Bonnet',               'hat',    90),
  ('hat_headphones', 'Casque audio',         'hat',   150),
  ('hat_wizard',     'Chapeau de sorcier',   'hat',   300),
  ('hat_crown',      'Couronne',             'hat',   600),
  ('hat_halo',       'Auréole',              'hat',   450),
  ('face_glasses',   'Lunettes',             'face',   40),
  ('face_sunglasses','Lunettes de soleil',   'face',   90),
  ('face_visor',     'Visière néon',         'face',  250),
  ('top_hoodie',     'Sweat à capuche',      'top',    80),
  ('top_jacket',     'Veste',                'top',   140),
  ('top_jersey',     'Maillot',              'top',   120),
  ('top_suit',       'Costume',              'top',   350),
  ('fx_sparkles',    'Étincelles',           'effect', 200),
  ('fx_aura',        'Aura',                 'effect', 400),
  ('fx_rainbow',     'Arc-en-ciel',          'effect', 700),
  ('pet_blob',       'Petit Blopb',          'pet',   500),
  ('pet_cat',        'Chat',                 'pet',   550)
on conflict (item) do update set name = excluded.name, slot = excluded.slot, price = excluded.price;
