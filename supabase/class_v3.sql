-- =====================================================================
--  « Ma classe » v3 de BlopbLauncher : un même perso sur plusieurs PC.
--  À coller UNE fois dans Supabase (après class.sql et class_v2.sql) : SQL Editor → New query → Run
--  (si Supabase propose « Run and enable RLS », choisis-le). On peut le relancer sans risque.
--
--  Principe : chaque PC a son compte anonyme. Un PC peut être « lié » au perso d'un autre PC grâce à un
--  code de liaison (8 caractères, valable 15 minutes, créé depuis le PC qui a le bon perso).
--  Le perso en double du PC lié est alors fusionné (points, temps, objets) puis supprimé.
--  On ne peut JAMAIS prendre la place de quelqu'un juste avec son pseudo.
-- =====================================================================

create extension if not exists pgcrypto with schema extensions;
create schema if not exists private;
revoke all on schema private from public, anon, authenticated;

-- PC liés : compte anonyme du PC → perso utilisé.
create table if not exists public.profile_devices (
  auth_uid    uuid primary key references auth.users(id) on delete cascade,
  profile_id  uuid not null references public.profiles(id) on delete cascade
);

alter table public.profile_devices enable row level security;
drop policy if exists "mon pc" on public.profile_devices;
create policy "mon pc" on public.profile_devices for select to authenticated using (auth_uid = auth.uid());
revoke all on public.profile_devices from anon, authenticated;
grant select on public.profile_devices to authenticated;

create table if not exists private.link_codes (
  code        text primary key,
  profile_id  uuid not null,
  expires     timestamptz not null
);

create table if not exists private.link_attempts (
  at   timestamptz not null default now(),
  uid  uuid
);

alter table private.link_codes enable row level security;
alter table private.link_attempts enable row level security;

-- Le perso de ce PC : celui auquel il est lié, sinon le sien.
create or replace function public.me()
returns uuid language sql stable security definer set search_path = public as $$
  select coalesce((select d.profile_id from public.profile_devices d where d.auth_uid = auth.uid()), auth.uid());
$$;

revoke all on function public.me() from public;
grant execute on function public.me() to authenticated;

create or replace function public.my_profile_id()
returns uuid language sql stable security definer set search_path = public as $$
  select public.me();
$$;

revoke all on function public.my_profile_id() from public;
grant execute on function public.my_profile_id() to authenticated;

-- ---------------------------------------------------------------------
--  Règles d'accès : « mon profil » = le perso de ce PC (lié ou non)
-- ---------------------------------------------------------------------
drop policy if exists "mon profil" on public.profiles;
create policy "mon profil" on public.profiles for select to authenticated using (id = public.me());
drop policy if exists "creer mon profil" on public.profiles;
create policy "creer mon profil" on public.profiles for insert to authenticated with check (id = auth.uid());
drop policy if exists "modifier mon profil" on public.profiles;
create policy "modifier mon profil" on public.profiles for update to authenticated using (id = public.me()) with check (id = public.me());

drop policy if exists "mes journees" on public.work_days;
create policy "mes journees" on public.work_days for select to authenticated using (user_id = public.me());

drop policy if exists "mes achats" on public.purchases;
create policy "mes achats" on public.purchases for select to authenticated using (user_id = public.me());

-- ---------------------------------------------------------------------
--  Codes de liaison
-- ---------------------------------------------------------------------
create or replace function public.create_link_code()
returns text language plpgsql security definer set search_path = public as $$
declare
  mine uuid := public.me();
  alphabet text := 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
  c text := '';
  i integer;
begin
  if auth.uid() is null then raise exception 'non connecte'; end if;
  if not exists (select 1 from public.profiles where id = mine) then raise exception 'cree d''abord ton perso'; end if;
  delete from private.link_codes where profile_id = mine or expires < now();
  for i in 1..8 loop
    c := c || substr(alphabet, 1 + get_byte(extensions.gen_random_bytes(1), 0) % 32, 1);
  end loop;
  insert into private.link_codes (code, profile_id, expires) values (c, mine, now() + interval '15 minutes');
  return c;
end $$;

-- Lie ce PC au perso du code. Renvoie l'id du perso, ou null si le code est faux / expiré.
create or replace function public.use_link_code(p_code text)
returns uuid language plpgsql security definer set search_path = public as $$
declare
  caller uuid := auth.uid();
  wanted text := upper(btrim(coalesce(p_code, '')));
  target uuid;
  old uuid;
  o public.profiles%rowtype;
begin
  if caller is null then raise exception 'non connecte'; end if;
  if (select count(*) from private.link_attempts where at > now() - interval '10 minutes') >= 30 then
    raise exception 'trop d''essais, reessaie dans 10 minutes';
  end if;
  delete from private.link_codes where expires < now();
  select profile_id into target from private.link_codes where code = wanted;
  if target is null or not exists (select 1 from public.profiles where id = target) then
    insert into private.link_attempts (uid) values (caller);
    return null;
  end if;

  old := public.me();
  if old <> target then
    select * into o from public.profiles where id = old;
    if found then
      -- Fusion du perso en double dans le bon perso, puis suppression du double.
      update public.profiles t
         set points = t.points + o.points,
             total_seconds = t.total_seconds + o.total_seconds,
             owned = array(select distinct x from unnest(t.owned || o.owned) as x),
             cleaned = array(select distinct x from unnest(t.cleaned || o.cleaned) as x)
       where t.id = target;
      insert into public.work_days (user_id, day, seconds)
        select target, w.day, w.seconds from public.work_days w where w.user_id = old
        on conflict (user_id, day) do update set seconds = least(public.work_days.seconds + excluded.seconds, 14 * 3600);
      insert into public.purchases (user_id, item, price, bought_at)
        select target, p.item, p.price, p.bought_at from public.purchases p where p.user_id = old
        on conflict (user_id, item) do nothing;
      update public.profile_devices set profile_id = target where profile_id = old;
      delete from public.profiles where id = old;
    end if;
  end if;

  insert into public.profile_devices (auth_uid, profile_id) values (caller, target)
  on conflict (auth_uid) do update set profile_id = excluded.profile_id;
  delete from private.link_codes where code = wanted;
  return target;
end $$;

-- Supprimer mon perso (sur un PC lié : délie seulement ce PC).
create or replace function public.delete_my_profile()
returns void language plpgsql security definer set search_path = public as $$
declare
  caller uuid := auth.uid();
begin
  if caller is null then raise exception 'non connecte'; end if;
  if exists (select 1 from public.profile_devices where auth_uid = caller) then
    delete from public.profile_devices where auth_uid = caller;
  else
    delete from public.profiles where id = caller;
  end if;
end $$;

revoke all on function public.create_link_code() from public;
revoke all on function public.use_link_code(text) from public;
revoke all on function public.delete_my_profile() from public;
grant execute on function public.create_link_code() to authenticated;
grant execute on function public.use_link_code(text) to authenticated;
grant execute on function public.delete_my_profile() to authenticated;

-- ---------------------------------------------------------------------
--  Les fonctions existantes, maintenant sur « le perso de ce PC »
-- ---------------------------------------------------------------------
create or replace function public.heartbeat(p_working boolean)
returns void language plpgsql security definer set search_path = public as $$
declare
  mine uuid := public.me();
  p public.profiles%rowtype;
  today_secs integer;
  gain integer := 0;
begin
  if auth.uid() is null then raise exception 'non connecte'; end if;
  select * into p from public.profiles where id = mine for update;
  if not found then return; end if;

  if p.last_seen < now() - interval '3 minutes' then
    update public.profiles set online_since = now() where id = mine;
  end if;

  -- Deux PC liés allumés en même temps : le serveur ne compte toujours qu'une minute par minute.
  if p_working and (p.last_credit is null or p.last_credit <= now() - interval '55 seconds') then
    select seconds into today_secs from public.work_days where user_id = mine and day = current_date;
    if coalesce(today_secs, 0) < 14 * 3600 then gain := 60; end if;
  end if;

  update public.profiles
     set last_seen = now(), working = p_working,
         total_seconds = total_seconds + gain, points = points + gain / 60,
         last_credit = case when gain > 0 then now() else last_credit end
   where id = mine;

  if gain > 0 then
    insert into public.work_days (user_id, day, seconds) values (mine, current_date, gain)
    on conflict (user_id, day) do update set seconds = public.work_days.seconds + excluded.seconds;
  end if;
end $$;

create or replace function public.buy_item(p_item text)
returns integer language plpgsql security definer set search_path = public as $$
declare
  mine uuid := public.me();
  item_price integer;
  pts integer;
  own text[];
begin
  if auth.uid() is null then raise exception 'non connecte'; end if;
  select price into item_price from public.shop_items where item = p_item;
  if item_price is null then raise exception 'objet inconnu'; end if;
  select points, owned into pts, own from public.profiles where id = mine for update;
  if pts is null then raise exception 'profil introuvable'; end if;
  if p_item = any(own) then return pts; end if;
  if pts < item_price then raise exception 'pas assez de points'; end if;
  update public.profiles set points = points - item_price, owned = array_append(owned, p_item) where id = mine;
  insert into public.purchases (user_id, item, price) values (mine, p_item, item_price)
  on conflict (user_id, item) do update set price = excluded.price, bought_at = now();
  return pts - item_price;
end $$;

create or replace function public.sell_item(p_item text)
returns integer language plpgsql security definer set search_path = public as $$
declare
  mine uuid := public.me();
  pts integer;
  own text[];
  refund integer;
begin
  if auth.uid() is null then raise exception 'non connecte'; end if;
  select points, owned into pts, own from public.profiles where id = mine for update;
  if pts is null then raise exception 'profil introuvable'; end if;
  if not (p_item = any(own)) then raise exception 'objet pas possede'; end if;
  select price into refund from public.purchases where user_id = mine and item = p_item;
  if refund is null then select price into refund from public.shop_items where item = p_item; end if;
  refund := coalesce(refund, 0);
  update public.profiles
     set points = points + refund,
         owned = array_remove(owned, p_item),
         house = case when jsonb_typeof(house -> 'placed') = 'array'
                      then jsonb_set(house, '{placed}', coalesce((select jsonb_agg(e) from jsonb_array_elements(house -> 'placed') e where e ->> 'i' is distinct from p_item), '[]'::jsonb))
                      else house end
   where id = mine;
  delete from public.purchases where user_id = mine and item = p_item;
  return pts + refund;
end $$;

create or replace function public.clean_spot(p_spot text)
returns integer language plpgsql security definer set search_path = public as $$
declare
  mine uuid := public.me();
  spot_cost integer;
  pts integer;
  done text[];
begin
  if auth.uid() is null then raise exception 'non connecte'; end if;
  select cost into spot_cost from public.house_spots where spot = p_spot;
  if spot_cost is null then raise exception 'coin inconnu'; end if;
  select points, cleaned into pts, done from public.profiles where id = mine for update;
  if pts is null then raise exception 'profil introuvable'; end if;
  if p_spot = any(done) then return pts; end if;
  if pts < spot_cost then raise exception 'pas assez de points'; end if;
  update public.profiles set points = points - spot_cost, cleaned = array_append(cleaned, p_spot) where id = mine;
  return pts - spot_cost;
end $$;

create or replace function public.save_house(p_house jsonb)
returns void language plpgsql security definer set search_path = public as $$
declare
  mine uuid := public.me();
  own text[];
  e jsonb;
  seen text[] := '{}';
  item_slot text;
begin
  if auth.uid() is null then raise exception 'non connecte'; end if;
  if coalesce(jsonb_typeof(p_house), '') <> 'object' or coalesce(jsonb_typeof(p_house -> 'placed'), '') <> 'array' then
    raise exception 'maison invalide';
  end if;
  if jsonb_array_length(p_house -> 'placed') > 80 then raise exception 'trop d''objets'; end if;
  select owned into own from public.profiles where id = mine;
  if own is null then raise exception 'profil introuvable'; end if;
  for e in select * from jsonb_array_elements(p_house -> 'placed') loop
    if jsonb_typeof(e -> 'x') <> 'number' or jsonb_typeof(e -> 'y') <> 'number'
       or (e ->> 'x')::numeric not between -200 and 1200 or (e ->> 'y')::numeric not between -200 and 800 then
      raise exception 'position invalide';
    end if;
    if not ((e ->> 'i') = any(own)) or (e ->> 'i') = any(seen) then
      raise exception 'objet non possede : %', e ->> 'i';
    end if;
    select slot into item_slot from public.shop_items where item = e ->> 'i';
    if item_slot is null or item_slot not in ('furniture', 'decor') then
      raise exception 'pas un meuble : %', e ->> 'i';
    end if;
    seen := array_append(seen, e ->> 'i');
  end loop;
  update public.profiles set house = jsonb_build_object('placed', p_house -> 'placed') where id = mine;
end $$;

-- Les membres de MA classe (le perso de ce PC sert de référence).
create or replace view public.class_members as
select p.id, p.name, p.avatar, p.stats, p.points, p.total_seconds, p.created_at, p.discreet,
       case when p.discreet and p.id <> public.me() then null else p.last_seen end    as last_seen,
       case when p.discreet and p.id <> public.me() then null else p.online_since end as online_since,
       case when p.discreet and p.id <> public.me() then null else p.working end      as working,
       coalesce((select sum(w.seconds) from public.work_days w where w.user_id = p.id and w.day > current_date - 7), 0)::integer as week_seconds,
       coalesce((select w.seconds from public.work_days w where w.user_id = p.id and w.day = current_date), 0)::integer as today_seconds,
       p.house, p.cleaned
  from public.profiles p
 where p.class_code = (select me.class_code from public.profiles me where me.id = public.me());

revoke all on public.class_members from anon, authenticated;
grant select on public.class_members to authenticated;
