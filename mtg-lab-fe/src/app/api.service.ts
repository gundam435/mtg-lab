import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

const BASE = 'http://localhost:5063/api';
export const IMAGE_BASE = `${BASE}/images`;

export interface GameSummary {
  id: number;
  format: string;
  status: string;
  turn: number;
  phase: string | null;
  result: string | null;
  startedAt: string;
  endedAt: string | null;
}

export interface Game extends GameSummary {
  playerDeckVersionId: number | null;
  opponentDeckVersionId: number | null;
  onThePlay: string | null;
  activeSeat: string | null;
  prioritySeat: string | null;
  resultReason: string | null;
}

export interface GamePlayer {
  id: number;
  gameId: number;
  seat: string;        // player | opponent
  life: number;
  manaPool: string;    // JSON
  counters: string;    // JSON
}

export interface GameCard {
  id: number;
  gameId: number;
  cardName: string;
  ownerSeat: string;
  controllerSeat: string;
  zone: string;        // library | hand | battlefield | graveyard | exile | stack | command
  position: number;
  tapped: boolean;
  faceDown: boolean;
  isToken: boolean;
  counters: string;    // JSON
  attachedToId: number | null;
  annotation: string | null;
}

export interface GameLogEntry {
  id: number;
  seq: number;
  actor: string;
  actionType: string;
  description: string | null;
  createdAt: string;
}

export interface GameState {
  game: Game;
  players: GamePlayer[];
  zoneCounts: Record<string, number>;
  cards: GameCard[];
  recentLog: GameLogEntry[];
}

export interface DeckSummary {
  id: number;
  name: string;
  format: string;
  archetype: string | null;
  versions: number;
  latestVersion: number | null;
}

@Injectable({ providedIn: 'root' })
export class ApiService {
  private http = inject(HttpClient);

  games(status?: string): Observable<GameSummary[]> {
    const params: Record<string, string> = {};
    if (status) params['status'] = status;
    return this.http.get<GameSummary[]>(`${BASE}/games`, { params });
  }

  game(id: number): Observable<GameState> {
    return this.http.get<GameState>(`${BASE}/games/${id}`);
  }

  // Every action returns the full new state, so callers can apply it directly.
  action(gameId: number, type: string, payload: Record<string, unknown>,
         actor = 'player', description?: string): Observable<GameState> {
    return this.http.post<GameState>(`${BASE}/games/${gameId}/action`,
      { type, actor, payload, description });
  }

  decks(format?: string): Observable<DeckSummary[]> {
    const params: Record<string, string> = {};
    if (format) params['format'] = format;
    return this.http.get<DeckSummary[]>(`${BASE}/decks`, { params });
  }

  // Card art served in-place from the Cockatrice cache. Returns a URL the
  // <img> tag can load directly; 404s fall back to a placeholder in the view.
  imageUrl(cardName: string): string {
    return `${IMAGE_BASE}/${encodeURIComponent(cardName)}`;
  }
}
