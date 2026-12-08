// Game rules for both variants with 3 players. Mirrors src/Cube4.Engine/Rules (C#).
import {
	ALL_PANES,
	CELLS,
	COPIES_OF,
	LINES,
	LINES_THROUGH,
	PANE_INDEX,
	PLAYERS,
	isPlayable,
	squareCount,
	type Pane,
	type Variant
} from './geometry';

export interface Move {
	pane: Pane;
	cell: number;
}

export interface GameResult {
	draw: boolean;
	/** Placement per seat (1 = first); shared places repeat. */
	placements: number[];
	clean: boolean;
	holders: number[];
	lines: number[][];
}

export const ALL_PLAYERS = 0b111;

/**
 * Players holding a line are ranked ahead of players who don't. Among holders the mover comes first,
 * then the others in turn order after the mover. Non-holders share the next place.
 */
export function computePlacements(mover: number, holds: boolean[]): number[] {
	const n = holds.length;
	const placements = new Array<number>(n).fill(0);
	let place = 1;
	for (let k = 0; k < n; k++) {
		const seat = (mover + k) % n;
		if (holds[seat]) placements[seat] = place++;
	}
	for (let s = 0; s < n; s++) if (!holds[s]) placements[s] = place;
	return placements;
}

/** Marks on squares plus the resolved owner mask of every cell. Used by games and the sandbox. */
export class Position {
	readonly marks = new Int8Array(7 * CELLS).fill(-1);
	readonly masks = new Uint8Array(CELLS);

	constructor(readonly variant: Variant) {}

	markAt(pane: Pane, cell: number): number {
		return this.marks[PANE_INDEX[pane] * CELLS + cell];
	}

	/** Sets or clears (-1) a square and re-resolves its cell. */
	set(pane: Pane, cell: number, player: number): void {
		this.marks[PANE_INDEX[pane] * CELLS + cell] = player;
		this.masks[cell] = this.computeMask(cell);
	}

	copyCounts(cell: number): number[] {
		const counts = [0, 0, 0];
		for (const pane of COPIES_OF[cell]) {
			if (this.variant === 'cube4' && pane !== 'L') continue;
			const m = this.markAt(pane, cell);
			if (m >= 0) counts[m]++;
		}
		return counts;
	}

	/** -1 nobody, 0..2 a single owner, -2 wildcard (tie for the most). */
	owner(cell: number): number {
		switch (this.masks[cell]) {
			case 0:
				return -1;
			case 1:
				return 0;
			case 2:
				return 1;
			case 4:
				return 2;
			default:
				return -2;
		}
	}

	/** Seats a cell counts for. */
	countsFor(cell: number): number[] {
		const m = this.masks[cell];
		return [0, 1, 2].filter((p) => (m & (1 << p)) !== 0);
	}

	completedLines(player: number): number[][] {
		const bit = 1 << player;
		return LINES.filter((l) => (this.masks[l[0]] & this.masks[l[1]] & this.masks[l[2]] & this.masks[l[3]] & bit) !== 0);
	}

	/** Empty squares that would complete a line for the player if they claimed it. */
	threatSquares(player: number): Move[] {
		const out: Move[] = [];
		const panes = this.variant === 'cube4' ? (['L'] as Pane[]) : ALL_PANES;
		const bit = 1 << player;
		for (const pane of panes)
			for (let cell = 0; cell < CELLS; cell++) {
				if (!isPlayable(this.variant, pane, cell) || this.markAt(pane, cell) >= 0) continue;
				this.set(pane, cell, player);
				const wins = LINES_THROUGH[cell].some((li) => {
					const l = LINES[li];
					return (this.masks[l[0]] & this.masks[l[1]] & this.masks[l[2]] & this.masks[l[3]] & bit) !== 0;
				});
				this.set(pane, cell, -1);
				if (wins) out.push({ pane, cell });
			}
		return out;
	}

	private computeMask(cell: number): number {
		const counts = this.copyCounts(cell);
		const max = Math.max(...counts);
		if (max === 0) return 0;
		let mask = 0,
			leaders = 0;
		for (let p = 0; p < PLAYERS; p++)
			if (counts[p] === max) {
				mask |= 1 << p;
				leaders++;
			}
		return leaders === 1 ? mask : ALL_PLAYERS;
	}
}

export type MoveError = 'none' | 'game_over' | 'invalid_square' | 'square_taken';

export class Game {
	readonly position: Position;
	readonly moves: Move[] = [];
	result: GameResult | null = null;

	constructor(readonly variant: Variant) {
		this.position = new Position(variant);
	}

	static replay(variant: Variant, moves: Move[]): Game {
		const g = new Game(variant);
		for (const m of moves) g.apply(m);
		return g;
	}

	get turn(): number {
		return this.moves.length % PLAYERS;
	}

	get over(): boolean {
		return this.result !== null;
	}

	validate(m: Move): MoveError {
		if (this.over) return 'game_over';
		if (!isPlayable(this.variant, m.pane, m.cell)) return 'invalid_square';
		if (this.position.markAt(m.pane, m.cell) >= 0) return 'square_taken';
		return 'none';
	}

	apply(m: Move): GameResult | null {
		const err = this.validate(m);
		if (err !== 'none') throw new Error(`Illegal move: ${err}`);
		const mover = this.turn;
		this.position.set(m.pane, m.cell, mover);
		this.moves.push(m);
		this.result = this.evaluate(mover, m.cell);
		return this.result;
	}

	undo(): void {
		const m = this.moves.pop();
		if (!m) return;
		this.position.set(m.pane, m.cell, -1);
		this.result = null;
	}

	legalMoves(): Move[] {
		if (this.over) return [];
		const out: Move[] = [];
		const panes = this.variant === 'cube4' ? (['L'] as Pane[]) : ALL_PANES;
		for (const pane of panes)
			for (let cell = 0; cell < CELLS; cell++)
				if (isPlayable(this.variant, pane, cell) && this.position.markAt(pane, cell) < 0) out.push({ pane, cell });
		return out;
	}

	private evaluate(mover: number, changed: number): GameResult | null {
		const masks = this.position.masks;
		const holds = [false, false, false];
		const lines: number[][] = [];
		for (const li of LINES_THROUGH[changed]) {
			const l = LINES[li];
			const m = masks[l[0]] & masks[l[1]] & masks[l[2]] & masks[l[3]];
			if (m === 0) continue;
			lines.push(l);
			for (let p = 0; p < PLAYERS; p++) if (m & (1 << p)) holds[p] = true;
		}
		if (lines.length > 0) {
			const holders = [0, 1, 2].filter((p) => holds[p]);
			return { draw: false, placements: computePlacements(mover, holds), clean: holders.length === 1, holders, lines };
		}
		if (this.moves.length === squareCount(this.variant)) {
			return { draw: true, placements: [1, 1, 1], clean: false, holders: [], lines: [] };
		}
		return null;
	}
}

/** Win-quality factor for the winner's rating gain. */
export const winQuality = (holders: number) => (holders <= 1 ? 1 : holders === 2 ? 0.6 : 0.3);
