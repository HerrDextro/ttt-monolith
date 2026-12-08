// Static geometry of the 4×4×4 cube. Mirrors src/Cube4.Engine/Geometry (C#).
// Coordinates are 0-based with the origin at the bottom-left of the first grid:
// x = column (left → right), y = row (bottom → top), z = grid/layer (first = bottom).

export type Variant = 'cube4' | 'tesseract';
export type Pane = 'L' | 'T0' | 'T1' | 'F0' | 'F1' | 'S0' | 'S1';

export interface Coord {
	x: number;
	y: number;
	z: number;
}

export const PLAYERS = 3;
export const CELLS = 64;
export const ALL_PANES: Pane[] = ['L', 'T0', 'T1', 'F0', 'F1', 'S0', 'S1'];
export const DIAGONAL_PANES: Pane[] = ['T0', 'T1', 'F0', 'F1', 'S0', 'S1'];
export const PANE_INDEX: Record<Pane, number> = { L: 0, T0: 1, T1: 2, F0: 3, F1: 4, S0: 5, S1: 6 };

export const index = (x: number, y: number, z: number) => x + 4 * y + 16 * z;
export const coord = (i: number): Coord => ({ x: i & 3, y: (i >> 2) & 3, z: i >> 4 });

export function onPane(pane: Pane, cell: number): boolean {
	const { x, y, z } = coord(cell);
	switch (pane) {
		case 'L':
			return true;
		case 'T0':
			return x === y;
		case 'T1':
			return x + y === 3;
		case 'F0':
			return x === z;
		case 'F1':
			return x + z === 3;
		case 'S0':
			return y === z;
		case 'S1':
			return y + z === 3;
	}
}

/** For each cell, the panes holding a copy of it (always starting with L). */
export const COPIES_OF: Pane[][] = Array.from({ length: CELLS }, (_, c) => ALL_PANES.filter((p) => onPane(p, c)));

export const isHot = (cell: number) => COPIES_OF[cell].length === 4;

/** The 76 winning lines, each four cell indices. Same order as the C# engine. */
export const LINES: number[][] = (() => {
	const lines: number[][] = [];
	for (let dx = -1; dx <= 1; dx++)
		for (let dy = -1; dy <= 1; dy++)
			for (let dz = -1; dz <= 1; dz++) {
				const first = dx !== 0 ? dx : dy !== 0 ? dy : dz;
				if (first <= 0) continue;
				for (let x = 0; x < 4; x++)
					for (let y = 0; y < 4; y++)
						for (let z = 0; z < 4; z++) {
							const pts: number[] = [];
							for (let i = 0; i < 4; i++) {
								const X = x + dx * i,
									Y = y + dy * i,
									Z = z + dz * i;
								if (X < 0 || X > 3 || Y < 0 || Y > 3 || Z < 0 || Z > 3) break;
								pts.push(index(X, Y, Z));
							}
							if (pts.length === 4) lines.push(pts);
						}
			}
	return lines;
})();

export const LINES_THROUGH: number[][] = (() => {
	const through: number[][] = Array.from({ length: CELLS }, () => []);
	LINES.forEach((line, li) => line.forEach((c) => through[c].push(li)));
	return through;
})();

export const squareCount = (v: Variant) => (v === 'cube4' ? 64 : 160);

export const isPlayable = (v: Variant, pane: Pane, cell: number) =>
	cell >= 0 && cell < CELLS && (v === 'cube4' ? pane === 'L' : onPane(pane, cell));

/** Drawing of each pane as a 4×4 grid: (row, col) → cell. Row 0 is drawn at the top. */
export interface PaneLayout {
	pane: Pane;
	label: string;
	rowAxis: string;
	colAxis: string;
	cellAt: (row: number, col: number) => number;
}

export function layerLayout(z: number): PaneLayout {
	return { pane: 'L', label: `Layer ${z + 1}`, rowAxis: 'y', colAxis: 'x', cellAt: (r, c) => index(c, 3 - r, z) };
}

export const DIAGONAL_LAYOUTS: PaneLayout[] = [
	{ pane: 'T0', label: 'x = y', rowAxis: 'layer', colAxis: 'x', cellAt: (r, c) => index(c, c, 3 - r) },
	{ pane: 'T1', label: 'x + y = 3', rowAxis: 'layer', colAxis: 'x', cellAt: (r, c) => index(c, 3 - c, 3 - r) },
	{ pane: 'F0', label: 'x = z', rowAxis: 'y', colAxis: 'x', cellAt: (r, c) => index(c, 3 - r, c) },
	{ pane: 'F1', label: 'x + z = 3', rowAxis: 'y', colAxis: 'x', cellAt: (r, c) => index(c, 3 - r, 3 - c) },
	{ pane: 'S0', label: 'y = z', rowAxis: 'x', colAxis: 'y', cellAt: (r, c) => index(3 - r, c, c) },
	{ pane: 'S1', label: 'y + z = 3', rowAxis: 'x', colAxis: 'y', cellAt: (r, c) => index(3 - r, c, 3 - c) }
];

export const PANE_GROUP: Record<Pane, 'layer' | 'top' | 'front' | 'side'> = {
	L: 'layer',
	T0: 'top',
	T1: 'top',
	F0: 'front',
	F1: 'front',
	S0: 'side',
	S1: 'side'
};
