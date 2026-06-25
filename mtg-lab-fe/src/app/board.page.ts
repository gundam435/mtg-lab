import { Component, OnDestroy, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ApiService, GameCard, GamePlayer, GameState, GameSummary } from './api.service';

const ZONES = ['battlefield', 'hand', 'graveyard', 'exile', 'stack', 'command', 'library'] as const;
type Zone = typeof ZONES[number];

@Component({
  selector: 'app-board',
  imports: [CommonModule, FormsModule],
  templateUrl: './board.page.html',
  styleUrl: './board.page.scss'
})
export class BoardPage implements OnDestroy {
  private api = inject(ApiService);

  zones = ZONES;
  games = signal<GameSummary[]>([]);
  selectedId = signal<number | null>(null);
  state = signal<GameState | null>(null);
  error = signal<string | null>(null);
  autoRefresh = signal<boolean>(true);
  private timer: ReturnType<typeof setInterval> | null = null;

  player = computed(() => this.seat('player'));
  opponent = computed(() => this.seat('opponent'));

  selectedId2 = signal<number | null>(null);          // selected GameCard id
  selected = computed<GameCard | null>(() =>
    this.state()?.cards.find(c => c.id === this.selectedId2()) ?? null);

  manaColors = ['W', 'U', 'B', 'R', 'G', 'C'] as const;
  phases = ['untap', 'upkeep', 'draw', 'main1', 'combat', 'main2', 'end', 'cleanup'] as const;
  zoneTargets = ['battlefield', 'hand', 'graveyard', 'exile', 'stack', 'command'] as const;

  constructor() {
    this.loadGames();
    this.timer = setInterval(() => {
      if (this.autoRefresh() && this.selectedId() != null) this.refresh();
    }, 2000);
  }

  ngOnDestroy() { if (this.timer) clearInterval(this.timer); }

  loadGames() {
    this.api.games().subscribe({
      next: g => {
        this.games.set(g);
        if (this.selectedId() == null && g.length) this.select(g[0].id);
      },
      error: e => this.error.set(String(e?.message ?? e)),
    });
  }

  select(id: number) {
    this.selectedId.set(id);
    this.refresh();
  }

  refresh() {
    const id = this.selectedId();
    if (id == null) return;
    this.api.game(id).subscribe({
      next: s => { this.state.set(s); this.error.set(null); },
      error: e => this.error.set(String(e?.message ?? e)),
    });
  }

  private seat(s: string): GamePlayer | null {
    return this.state()?.players.find(p => p.seat === s) ?? null;
  }

  // --- action helpers: every call applies the returned state immediately ---
  private run(type: string, payload: Record<string, unknown>, actor = 'player', desc?: string) {
    const id = this.selectedId();
    if (id == null) return;
    this.api.action(id, type, payload, actor, desc).subscribe({
      next: s => { this.state.set(s); this.error.set(null); },
      error: e => this.error.set(String(e?.error ?? e?.message ?? e)),
    });
  }

  draw(seat: string, count = 1) { this.run('draw', { seat, count }, seat); }
  adjustLife(seat: string, delta: number) { this.run('set_life', { seat, delta }, seat); }
  addMana(seat: string, color: string) { this.run('add_mana', { seat, mana: { [color]: 1 } }, seat); }
  clearMana(seat: string) { this.run('clear_mana', { seat }, seat); }
  untapAll(seat: string) { this.run('untap_all', { seat }, seat); }
  shuffle(seat: string) { this.run('shuffle', { seat }, seat); }
  mulligan(seat: string) { this.run('mulligan', { seat }, seat); }

  setPhase(phase: string) {
    const active = this.state()?.game.activeSeat ?? 'player';
    this.run('set_phase', { phase, prioritySeat: active }, 'system');
  }
  passPriority() { this.run('pass_priority', {}, 'system'); }

  nextTurn() {
    const g = this.state()?.game;
    if (!g) return;
    const active = g.activeSeat === 'player' ? 'opponent' : 'player';
    this.run('set_phase', { turn: (g.turn ?? 0) + 1, phase: 'untap', activeSeat: active, prioritySeat: active }, 'system');
    // untap the new active player's permanents
    setTimeout(() => this.run('untap_all', { seat: active }, active), 60);
  }

  // --- selected-card actions ---
  selectCard(c: GameCard) { this.selectedId2.set(this.selectedId2() === c.id ? null : c.id); }
  clearSelection() { this.selectedId2.set(null); }

  toggleTap(c: GameCard) { this.run('set_tapped', { cardId: c.id, tapped: !c.tapped }, c.controllerSeat); }
  moveSelected(zone: string, position?: number) {
    const c = this.selected(); if (!c) return;
    const payload: Record<string, unknown> = { cardId: c.id, toZone: zone };
    if (position !== undefined) payload['position'] = position;
    this.run('move_card', payload, c.controllerSeat, `${c.cardName} -> ${zone}`);
  }
  bumpCounter(c: GameCard, key: string, delta: number) {
    let cur = 0;
    try { cur = (JSON.parse(c.counters) as Record<string, number>)[key] ?? 0; } catch { /* ignore */ }
    this.run('set_counter', { cardId: c.id, key, value: Math.max(0, cur + delta) }, c.controllerSeat);
  }

  cardsIn(seat: string, zone: Zone): GameCard[] {
    return (this.state()?.cards ?? [])
      .filter(c => c.controllerSeat === seat && c.zone === zone)
      .sort((a, b) => a.position - b.position);
  }

  // A card's face is hidden if it's in a library (either seat), face-down, or in
  // the opponent's hand. Your own hand is visible to you.
  isHidden(c: GameCard): boolean {
    return c.zone === 'library'
      || c.faceDown
      || (c.zone === 'hand' && c.controllerSeat === 'opponent');
  }

  imageUrl(name: string) { return this.api.imageUrl(name); }

  pool(p: GamePlayer | null): string {
    if (!p) return '';
    try {
      const obj = JSON.parse(p.manaPool) as Record<string, number>;
      return Object.entries(obj).map(([k, v]) => `${v}${k}`).join(' ');
    } catch { return ''; }
  }

  counters(c: GameCard): string {
    try {
      const obj = JSON.parse(c.counters) as Record<string, number>;
      return Object.entries(obj).map(([k, v]) => `${k}:${v}`).join(' ');
    } catch { return ''; }
  }

  onImgError(ev: Event) {
    (ev.target as HTMLImageElement).classList.add('no-art');
  }
}
