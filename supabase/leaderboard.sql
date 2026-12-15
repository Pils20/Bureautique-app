-- =====================================================================
--  Classements en ligne de BlopbLauncher (et de tes futurs jeux)
--  À coller UNE fois dans Supabase : SQL Editor → New query → Run.
--  Un seul projet pour tous les jeux : chaque score a un « game » et un « board ».
-- =====================================================================

-- Les jeux autorisés et leurs plafonds anti-triche.
create table if not exists public.games (
  game            text primary key,
  max_score       numeric not null,          -- score maximum possible, toutes durées confondues
  max_per_second  numeric not null           -- score maximum par seconde de partie
);

-- Tous les scores envoyés.
create table if not exists public.scores (
  id          bigint generated always as identity primary key,
  game        text not null references public.games(game),
  board       text not null check (char_length(board) between 1 and 40),
  player      text not null check (char_length(btrim(player)) between 2 and 20),
  player_id   uuid not null,
  score       numeric not null check (score >= 0),
  seconds     integer not null check (seconds between 1 and 600),
  created_at  timestamptz not null default now()
);
create index if not exists scores_board_idx on public.scores (game, board, score desc);

-- Le classement : le meilleur score de chaque joueur, par jeu et par classement.
create or replace view public.leaderboard with (security_invoker = true) as
select distinct on (game, board, player_id)
       game, board, player, player_id, score, seconds, created_at
from public.scores
order by game, board, player_id, score desc, created_at asc;

-- Règles de sécurité : tout le monde peut lire ; on peut seulement AJOUTER un score réaliste ;
-- personne ne peut modifier ni supprimer un score (pas de règle « update » ni « delete »).
alter table public.games  enable row level security;
alter table public.scores enable row level security;

drop policy if exists "lecture des jeux" on public.games;
create policy "lecture des jeux" on public.games for select to anon, authenticated using (true);

drop policy if exists "lecture des scores" on public.scores;
create policy "lecture des scores" on public.scores for select to anon, authenticated using (true);

drop policy if exists "ajout de scores realistes" on public.scores;
create policy "ajout de scores realistes" on public.scores for insert to anon, authenticated
with check (
  exists (
    select 1 from public.games g
    where g.game = scores.game
      and scores.score <= g.max_score
      and scores.score <= g.max_per_second * scores.seconds
  )
);

grant select on public.games, public.scores, public.leaderboard to anon, authenticated;
grant insert on public.scores to anon, authenticated;

-- L'Aim trainer de BlopbLauncher : au plus 12 cibles par seconde (et 100 % en Tracking).
insert into public.games (game, max_score, max_per_second)
values ('blopb-aim', 1500, 12)
on conflict (game) do update set max_score = excluded.max_score, max_per_second = excluded.max_per_second;

-- Pour un autre jeu plus tard (ex. ton SHMUP), il suffira d'une ligne :
-- insert into public.games (game, max_score, max_per_second) values ('shmup', 10000000, 50000);
