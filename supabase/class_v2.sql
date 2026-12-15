-- =====================================================================
--  « Ma classe » v2 de BlopbLauncher : code dev, applis de travail communes, Ma maison,
--  inventaire et revente, nouveaux objets de la boutique.
--  À coller UNE fois dans Supabase (après class.sql) : SQL Editor → New query → Run.
--  On peut le relancer sans risque (rien n'est effacé).
--
--  Sécurité :
--  - le code dev n'est JAMAIS dans le launcher (le dépôt GitHub est public) : seule son empreinte
--    (bcrypt) est stockée ici, dans un schéma privé que l'API ne montre pas ; c'est le serveur qui vérifie ;
--  - 10 mauvais codes en 10 minutes (tous comptes confondus) = verrouillé 10 minutes ;
--  - les points ne bougent toujours que côté serveur (achat, revente, nettoyage de la maison).
--
--  ⚠ Ensuite, pour choisir TON code dev (au moins 10 caractères, garde-le pour toi), lance à part :
--    insert into private.dev_secret (id, code_hash)
--    values (1, extensions.crypt('TON-CODE-ICI', extensions.gen_salt('bf')))
--    on conflict (id) do update set code_hash = excluded.code_hash;
-- =====================================================================

create extension if not exists pgcrypto with schema extensions;

-- ---------------------------------------------------------------------
--  Partie privée (invisible depuis l'API)
-- ---------------------------------------------------------------------
create schema if not exists private;
revoke all on schema private from public, anon, authenticated;

create table if not exists private.dev_secret (
  id         integer primary key check (id = 1),
  code_hash  text not null
);

create table if not exists private.dev_attempts (
  at   timestamptz not null default now(),
  uid  uuid
);

-- Vrai si le code est le bon. Les mauvais essais sont notés (anti-devinette).
create or replace function private.dev_ok(p_code text)
returns boolean language plpgsql security definer set search_path = private, public, extensions as $$
declare
  h text;
begin
  if (select count(*) from private.dev_attempts where at > now() - interval '10 minutes') >= 10 then
    return false;
  end if;
  select code_hash into h from private.dev_secret where id = 1;
  if h is null or p_code is null or char_length(p_code) < 4 then
    insert into private.dev_attempts (uid) values (auth.uid());
    return false;
  end if;
  if extensions.crypt(p_code, h) = h then
    return true;
  end if;
  insert into private.dev_attempts (uid) values (auth.uid());
  return false;
end $$;

revoke all on function private.dev_ok(text) from public, anon, authenticated;

-- ---------------------------------------------------------------------
--  Réglages communs (lisibles par tous, modifiables seulement avec le code dev)
-- ---------------------------------------------------------------------
create table if not exists public.app_settings (
  key    text primary key,
  value  jsonb not null
);

alter table public.app_settings enable row level security;
drop policy if exists "reglages visibles" on public.app_settings;
create policy "reglages visibles" on public.app_settings for select to anon, authenticated using (true);
revoke all on public.app_settings from anon, authenticated;
grant select on public.app_settings to anon, authenticated;

insert into public.app_settings (key, value) values ('work_apps', '["devenv","Godot","rider64","Code","Unity","blender","aseprite","krita","Photoshop","Illustrator","WINWORD","EXCEL","POWERPNT","ONENOTE","notepad++","idea64","pycharm64","Figma","Obsidian","Notion","GitHubDesktop","Tiled","Acrobat","AcroRd32","LM Studio"]'::jsonb)
on conflict (key) do nothing;

-- Le launcher vérifie le code (menu dev des Paramètres).
create or replace function public.dev_check(p_code text)
returns boolean language plpgsql security definer set search_path = public as $$
begin
  if auth.uid() is null then return false; end if;
  return private.dev_ok(p_code);
end $$;

-- Le dev publie la liste des applis de travail pour tout le monde.
create or replace function public.dev_set_work_apps(p_code text, p_apps text[])
returns boolean language plpgsql security definer set search_path = public as $$
declare
  app text;
begin
  if auth.uid() is null or not private.dev_ok(p_code) then return false; end if;
  if p_apps is null or cardinality(p_apps) = 0 or cardinality(p_apps) > 100 then
    raise exception 'liste vide ou trop longue (100 applis max)';
  end if;
  foreach app in array p_apps loop
    if app !~ '^[A-Za-z0-9 ._+-]{1,40}$' then
      raise exception 'nom d''appli invalide : %', app;
    end if;
  end loop;
  insert into public.app_settings (key, value) values ('work_apps', to_jsonb(p_apps))
  on conflict (key) do update set value = excluded.value;
  return true;
end $$;

revoke all on function public.dev_check(text) from public;
revoke all on function public.dev_set_work_apps(text, text[]) from public;
grant execute on function public.dev_check(text) to authenticated;
grant execute on function public.dev_set_work_apps(text, text[]) to authenticated;

-- ---------------------------------------------------------------------
--  Ma maison : coins à nettoyer (payants) + meubles posés
-- ---------------------------------------------------------------------
alter table public.profiles add column if not exists cleaned text[] not null default '{}';
alter table public.profiles add column if not exists house jsonb not null default '{}'::jsonb;

create table if not exists public.house_spots (
  spot  text primary key,
  name  text not null,
  cost  integer not null check (cost >= 0)
);

alter table public.house_spots enable row level security;
drop policy if exists "coins visibles" on public.house_spots;
create policy "coins visibles" on public.house_spots for select to anon, authenticated using (true);
revoke all on public.house_spots from anon, authenticated;
grant select on public.house_spots to anon, authenticated;

insert into public.house_spots (spot, name, cost) values
  ('web_tl',        'Toile d''araignée (coin gauche)',  30),
  ('web_tr',        'Toile d''araignée (coin droit)',   30),
  ('web_mid',       'Toile d''araignée qui pend',       25),
  ('board_window',  'Fenêtre condamnée',               120),
  ('crack',         'Mur fissuré et papier arraché',    80),
  ('broken_shelf',  'Étagère effondrée',               100),
  ('broken_sofa',   'Vieux canapé éventré',            150),
  ('broken_table',  'Table cassée',                     90),
  ('hole_floor',    'Trou dans le parquet',            110),
  ('trash',         'Tas de cartons et de déchets',     70),
  ('broken_lamp',   'Lampe renversée',                  50),
  ('dust_1',        'Tas de poussière',                 20),
  ('dust_2',        'Tas de poussière',                 20)
on conflict (spot) do update set name = excluded.name, cost = excluded.cost;

-- Nettoyer / réparer un coin de la maison (paie en points, vérifié par le serveur).
create or replace function public.clean_spot(p_spot text)
returns integer language plpgsql security definer set search_path = public as $$
declare
  me uuid := auth.uid();
  spot_cost integer;
  pts integer;
  done text[];
begin
  if me is null then raise exception 'non connecte'; end if;
  select cost into spot_cost from public.house_spots where spot = p_spot;
  if spot_cost is null then raise exception 'coin inconnu'; end if;
  select points, cleaned into pts, done from public.profiles where id = me for update;
  if pts is null then raise exception 'profil introuvable'; end if;
  if p_spot = any(done) then return pts; end if;
  if pts < spot_cost then raise exception 'pas assez de points'; end if;
  update public.profiles set points = points - spot_cost, cleaned = array_append(cleaned, p_spot) where id = me;
  return pts - spot_cost;
end $$;

-- Enregistrer la disposition des meubles : seulement des meubles / décos possédés, une fois chacun.
create or replace function public.save_house(p_house jsonb)
returns void language plpgsql security definer set search_path = public as $$
declare
  me uuid := auth.uid();
  own text[];
  e jsonb;
  seen text[] := '{}';
  item_slot text;
begin
  if me is null then raise exception 'non connecte'; end if;
  if coalesce(jsonb_typeof(p_house), '') <> 'object' or coalesce(jsonb_typeof(p_house -> 'placed'), '') <> 'array' then
    raise exception 'maison invalide';
  end if;
  if jsonb_array_length(p_house -> 'placed') > 80 then raise exception 'trop d''objets'; end if;
  select owned into own from public.profiles where id = me;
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
  update public.profiles set house = jsonb_build_object('placed', p_house -> 'placed') where id = me;
end $$;

revoke all on function public.clean_spot(text) from public;
revoke all on function public.save_house(jsonb) from public;
grant execute on function public.clean_spot(text) to authenticated;
grant execute on function public.save_house(jsonb) to authenticated;

-- ---------------------------------------------------------------------
--  Achats et revente (au prix payé)
-- ---------------------------------------------------------------------
create table if not exists public.purchases (
  user_id    uuid not null references public.profiles(id) on delete cascade,
  item       text not null,
  price      integer not null,
  bought_at  timestamptz not null default now(),
  primary key (user_id, item)
);

alter table public.purchases enable row level security;
drop policy if exists "mes achats" on public.purchases;
create policy "mes achats" on public.purchases for select to authenticated using (user_id = auth.uid());
revoke all on public.purchases from anon, authenticated;
grant select on public.purchases to authenticated;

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
  insert into public.purchases (user_id, item, price) values (me, p_item, item_price)
  on conflict (user_id, item) do update set price = excluded.price, bought_at = now();
  return pts - item_price;
end $$;

-- Revendre un objet : rendu au prix payé (ou au prix de la boutique pour les achats d'avant la v2).
create or replace function public.sell_item(p_item text)
returns integer language plpgsql security definer set search_path = public as $$
declare
  me uuid := auth.uid();
  pts integer;
  own text[];
  refund integer;
begin
  if me is null then raise exception 'non connecte'; end if;
  select points, owned into pts, own from public.profiles where id = me for update;
  if pts is null then raise exception 'profil introuvable'; end if;
  if not (p_item = any(own)) then raise exception 'objet pas possede'; end if;
  select price into refund from public.purchases where user_id = me and item = p_item;
  if refund is null then select price into refund from public.shop_items where item = p_item; end if;
  refund := coalesce(refund, 0);
  update public.profiles
     set points = points + refund,
         owned = array_remove(owned, p_item),
         house = case when jsonb_typeof(house -> 'placed') = 'array'
                      then jsonb_set(house, '{placed}', coalesce((select jsonb_agg(e) from jsonb_array_elements(house -> 'placed') e where e ->> 'i' is distinct from p_item), '[]'::jsonb))
                      else house end
   where id = me;
  delete from public.purchases where user_id = me and item = p_item;
  return pts + refund;
end $$;

revoke all on function public.buy_item(text) from public;
revoke all on function public.sell_item(text) from public;
grant execute on function public.buy_item(text) to authenticated;
grant execute on function public.sell_item(text) to authenticated;

-- ---------------------------------------------------------------------
--  Les membres de MA classe (+ maison, pour la visiter)
-- ---------------------------------------------------------------------
create or replace view public.class_members as
select p.id, p.name, p.avatar, p.stats, p.points, p.total_seconds, p.created_at, p.discreet,
       case when p.discreet and p.id <> auth.uid() then null else p.last_seen end    as last_seen,
       case when p.discreet and p.id <> auth.uid() then null else p.online_since end as online_since,
       case when p.discreet and p.id <> auth.uid() then null else p.working end      as working,
       coalesce((select sum(w.seconds) from public.work_days w where w.user_id = p.id and w.day > current_date - 7), 0)::integer as week_seconds,
       coalesce((select w.seconds from public.work_days w where w.user_id = p.id and w.day = current_date), 0)::integer as today_seconds,
       p.house, p.cleaned
  from public.profiles p
 where p.class_code = (select me.class_code from public.profiles me where me.id = auth.uid());

revoke all on public.class_members from anon, authenticated;
grant select on public.class_members to authenticated;

-- ---------------------------------------------------------------------
--  Boutique : 10 objets par catégorie (+ meubles et décos pour Ma maison)
-- ---------------------------------------------------------------------
insert into public.shop_items (item, name, slot, price) values
  -- Chapeaux
  ('hat_cap',        'Casquette',              'hat',    60),
  ('hat_bucket',     'Bob',                    'hat',    70),
  ('hat_beanie',     'Bonnet',                 'hat',    90),
  ('hat_beret',      'Béret',                  'hat',   110),
  ('hat_headphones', 'Casque audio',           'hat',   150),
  ('hat_catears',    'Oreilles de chat',       'hat',   180),
  ('hat_cowboy',     'Chapeau de cowboy',      'hat',   200),
  ('hat_wizard',     'Chapeau de sorcier',     'hat',   300),
  ('hat_halo',       'Auréole',                'hat',   450),
  ('hat_crown',      'Couronne',               'hat',   600),
  -- Visage
  ('face_freckles',  'Taches de rousseur',     'face',   30),
  ('face_bandage',   'Pansement',              'face',   35),
  ('face_glasses',   'Lunettes',               'face',   40),
  ('face_mustache',  'Moustache',              'face',   60),
  ('face_stars',     'Paillettes étoiles',     'face',   80),
  ('face_sunglasses','Lunettes de soleil',     'face',   90),
  ('face_patch',     'Bandeau de pirate',      'face',  100),
  ('face_monocle',   'Monocle',                'face',  120),
  ('face_hearts',    'Lunettes cœurs',         'face',  130),
  ('face_visor',     'Visière néon',           'face',  250),
  -- Hauts
  ('top_stripes',    'Marinière',              'top',    70),
  ('top_hoodie',     'Sweat à capuche',        'top',    80),
  ('top_dev',        'T-shirt </>',            'top',    90),
  ('top_overalls',   'Salopette',              'top',   110),
  ('top_jersey',     'Maillot',                'top',   120),
  ('top_jacket',     'Veste',                  'top',   140),
  ('top_lab',        'Blouse de labo',         'top',   150),
  ('top_puffer',     'Doudoune',               'top',   180),
  ('top_kimono',     'Kimono',                 'top',   260),
  ('top_suit',       'Costume',                'top',   350),
  -- Effets
  ('fx_bubbles',     'Bulles',                 'effect', 180),
  ('fx_sparkles',    'Étincelles',             'effect', 200),
  ('fx_leaves',      'Feuilles d''automne',    'effect', 200),
  ('fx_snow',        'Flocons',                'effect', 220),
  ('fx_notes',       'Notes de musique',       'effect', 230),
  ('fx_hearts',      'Cœurs',                  'effect', 250),
  ('fx_code',        'Pluie de code',          'effect', 300),
  ('fx_aura',        'Aura',                   'effect', 400),
  ('fx_fire',        'Flammes',                'effect', 500),
  ('fx_rainbow',     'Arc-en-ciel',            'effect', 700),
  -- Compagnons
  ('pet_duck',       'Canard',                 'pet',   400),
  ('pet_slime',      'Slime',                  'pet',   450),
  ('pet_blob',       'Petit Blopb',            'pet',   500),
  ('pet_bunny',      'Lapin',                  'pet',   520),
  ('pet_cat',        'Chat',                   'pet',   550),
  ('pet_dog',        'Chien',                  'pet',   550),
  ('pet_fox',        'Renard',                 'pet',   600),
  ('pet_owl',        'Chouette',               'pet',   620),
  ('pet_ghost',      'Fantôme',                'pet',   650),
  ('pet_robot',      'Robot',                  'pet',   800),
  -- Meubles (Ma maison)
  ('fur_table',      'Table basse',            'furniture', 150),
  ('fur_armchair',   'Fauteuil',               'furniture', 200),
  ('fur_bookshelf',  'Bibliothèque',           'furniture', 220),
  ('fur_desk',       'Bureau',                 'furniture', 250),
  ('fur_wardrobe',   'Armoire',                'furniture', 260),
  ('fur_chair',      'Chaise gamer',           'furniture', 280),
  ('fur_bed',        'Lit',                    'furniture', 300),
  ('fur_tv',         'Meuble télé',            'furniture', 320),
  ('fur_sofa',       'Canapé',                 'furniture', 350),
  ('fur_setup',      'PC gamer',               'furniture', 600),
  -- Décos (Ma maison)
  ('dec_plant',      'Plante verte',           'decor',   60),
  ('dec_poster',     'Poster',                 'decor',   80),
  ('dec_clock',      'Horloge',                'decor',   90),
  ('dec_lights',     'Guirlande lumineuse',    'decor',  100),
  ('dec_lavalamp',   'Lampe à lave',           'decor',  110),
  ('dec_rug',        'Tapis',                  'decor',  120),
  ('dec_plush',      'Peluche Blopb',          'decor',  130),
  ('dec_painting',   'Tableau',                'decor',  140),
  ('dec_guitar',     'Guitare',                'decor',  180),
  ('dec_aquarium',   'Aquarium',               'decor',  350)
on conflict (item) do update set name = excluded.name, slot = excluded.slot, price = excluded.price;
