import { describe, expect, it } from 'vitest';
import vectors from '../../../../testdata/vectors.json';
import { CELLS, COPIES_OF, LINES, isHot, isPlayable, ALL_PANES } from './geometry';
import { Game, Position, computePlacements } from './game';
import { formatMove, imperialCell, parseMove } from './notation';

interface Vector {
	name: string;
	variant: 'cube4' | 'tesseract';
	moves: string[];
	result: { over: boolean; draw: boolean; placements: number[] | null; clean: boolean; holders: number[] };
	owners: number[];
}

describe('geometry', () => {
	it('has 76 lines, 160 squares and 16 hot cells', () => {
		expect(LINES.length).toBe(76);
		let squares = 0;
		for (const p of ALL_PANES) for (let c = 0; c < CELLS; c++) if (isPlayable('tesseract', p, c)) squares++;
		expect(squares).toBe(160);
		expect([...Array(CELLS).keys()].filter(isHot).length).toBe(16);
		expect(COPIES_OF.every((c) => c.length === 2 || c.length === 4)).toBe(true);
	});
});

describe('notation', () => {
	it('converts to the old paper notation', () => {
		// Old "032" (z0, x3, y2 from the top) is new "310".
		const m = parseMove('cube4', '310')!;
		expect(imperialCell(m.cell)).toBe('032');
		expect(formatMove('cube4', m, 'imperial')).toBe('032');
		expect(formatMove('tesseract', parseMove('tesseract', 'T1:120')!, 'imperial')).toBe('T1:120');
		expect(parseMove('tesseract', 'T0:120')).toBeNull();
	});
});

describe('placements', () => {
	it('ranks the mover first, then turn order', () => {
		expect(computePlacements(0, [true, false, true])).toEqual([1, 3, 2]);
		expect(computePlacements(0, [false, true, false])).toEqual([2, 1, 2]);
		expect(computePlacements(2, [true, true, true])).toEqual([2, 3, 1]);
	});
});

describe('shared test vectors (same file the C# engine replays)', () => {
	for (const v of vectors as Vector[]) {
		it(v.name, () => {
			const g = new Game(v.variant);
			for (const t of v.moves) g.apply(parseMove(v.variant, t)!);
			expect(g.over).toBe(v.result.over);
			expect(g.result?.draw ?? false).toBe(v.result.draw);
			expect(g.result?.placements ?? null).toEqual(v.result.placements);
			expect(g.result?.clean ?? false).toBe(v.result.clean);
			expect(g.result?.holders ?? []).toEqual(v.result.holders);
			expect([...Array(CELLS).keys()].map((c) => g.position.owner(c))).toEqual(v.owners);
			expect(v.moves.map((t, i) => formatMove(v.variant, g.moves[i]))).toEqual(v.moves);
		});
	}
});

describe('sandbox analysis', () => {
	it('finds the square that completes a line', () => {
		const p = new Position('cube4');
		p.set('L', 0, 0);
		p.set('L', 1, 0);
		p.set('L', 2, 0);
		expect(p.threatSquares(0)).toEqual([{ pane: 'L', cell: 3 }]);
		p.set('L', 3, 0);
		expect(p.completedLines(0)).toEqual([[0, 1, 2, 3]]);
	});
});
