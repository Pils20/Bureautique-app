-- =====================================================================
--  « Ma classe » v5 de BlopbLauncher : outils de supervision du dev (menu dev des Paramètres).
--  À coller UNE fois dans Supabase (après class.sql … class_v4.sql) : SQL Editor → New query → Run.
--  Relançable sans risque.
--
--  Chaque fonction redemande le code dev au serveur (private.dev_ok) : sans le bon code, rien ne se passe,
--  et les mauvais essais comptent dans l'anti-devinette (10 en 10 minutes = bloqué).
-- =====================================================================

-- Tous les persos (toutes classes), pour le tableau de supervision.
create or replace function public.dev_profiles(p_code text)
returns jsonb language plpgsql security definer set search_path = public as $$
begin
  if auth.uid() is null or not private.dev_ok(p_code) then return null; end if;
  return coalesce((
    select jsonb_agg(jsonb_build_object(
             'id', p.id, 'name', p.name, 'class_code', p.class_code, 'points', p.points,
             'total_seconds', p.total_seconds, 'last_seen', p.last_seen, 'created_at', p.created_at,
             'avatar', p.avatar, 'owned', cardinality(p.owned),
             'devices', 1 + (select count(*) from public.profile_devices d where d.profile_id = p.id),
             'today_seconds', coalesce((select w.seconds from public.work_days w where w.user_id = p.id and w.day = current_date), 0))
           order by p.class_code, p.points desc)
      from public.profiles p), '[]'::jsonb);
end $$;

-- Supprimer un perso (doublon, compte de test, intrus…) : ses points, objets, maison et cartes partent avec.
create or replace function public.dev_delete_profile(p_code text, p_id uuid)
returns boolean language plpgsql security definer set search_path = public as $$
begin
  if auth.uid() is null or not private.dev_ok(p_code) then return false; end if;
  delete from public.profiles where id = p_id;
  return found;
end $$;

-- Ajouter / retirer des points (jamais en dessous de 0). Renvoie le nouveau total, ou null si refusé.
create or replace function public.dev_add_points(p_code text, p_id uuid, p_delta integer)
returns integer language plpgsql security definer set search_path = public as $$
declare
  result integer;
begin
  if auth.uid() is null or not private.dev_ok(p_code) then return null; end if;
  if p_delta is null or abs(p_delta) > 100000 then raise exception 'montant invalide'; end if;
  update public.profiles set points = greatest(0, points + p_delta) where id = p_id returning points into result;
  return result;
end $$;

-- Renommer un perso (pseudo déplacé…) ou le changer de classe.
create or replace function public.dev_update_profile(p_code text, p_id uuid, p_name text, p_class text)
returns boolean language plpgsql security definer set search_path = public as $$
begin
  if auth.uid() is null or not private.dev_ok(p_code) then return false; end if;
  if p_name is not null and char_length(btrim(p_name)) not between 2 and 20 then raise exception 'pseudo : 2 a 20 caracteres'; end if;
  if p_class is not null and upper(btrim(p_class)) !~ '^[A-Z0-9-]{3,24}$' then raise exception 'code de classe invalide'; end if;
  update public.profiles
     set name = coalesce(btrim(p_name), name),
         class_code = coalesce(upper(btrim(p_class)), class_code)
   where id = p_id;
  return found;
end $$;

revoke all on function public.dev_profiles(text) from public;
revoke all on function public.dev_delete_profile(text, uuid) from public;
revoke all on function public.dev_add_points(text, uuid, integer) from public;
revoke all on function public.dev_update_profile(text, uuid, text, text) from public;
grant execute on function public.dev_profiles(text) to authenticated;
grant execute on function public.dev_delete_profile(text, uuid) to authenticated;
grant execute on function public.dev_add_points(text, uuid, integer) to authenticated;
grant execute on function public.dev_update_profile(text, uuid, text, text) to authenticated;
