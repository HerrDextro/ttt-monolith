import { coord, index, isPlayable, type Pane, type Variant } from './geometry';
import type { Move } from './game';

export type NotationSystem = 'metric' | 'imperial';

const PANES = new Set(['L', 'T0', 'T1', 'F0', 'F1', 'S0', 'S1']);

/** Metric cell: "xyz", origin bottom-left of the first grid. */
export const metricCell = (cell: number) => {
	const { x, y, z } = coord(cell);
	return `${x}${y}${z}`;
};

/** Imperial (the old paper notation): "zxy" with y counted from the top. */
export const imperialCell = (cell: number) => {
	const { x, y, z } = coord(cell);
	return `${z}${x}${3 - y}`;
};

/**
 * Display notation. The Imperial toggle applies to Cube4 only; TTTesseract is always Metric.
 * Metric: Cube4 "310", TTTesseract "T1:120".
 */
export function formatMove(variant: Variant, m: Move, system: NotationSystem = 'metric'): string {
	if (variant === 'cube4') return system === 'imperial' ? imperialCell(m.cell) : metricCell(m.cell);
	return `${m.pane}:${metricCell(m.cell)}`;
}

export function formatCell(variant: Variant, cell: number, system: NotationSystem = 'metric'): string {
	return variant === 'cube4' && system === 'imperial' ? imperialCell(cell) : metricCell(cell);
}

/** Parses Metric notation ("310", "L:310", "T1:120") and checks the square exists. */
export function parseMove(variant: Variant, text: string): Move | null {
	let s = text.trim();
	let pane: Pane = 'L';
	const colon = s.indexOf(':');
	if (colon >= 0) {
		const p = s.slice(0, colon).toUpperCase();
		if (!PANES.has(p)) return null;
		pane = p as Pane;
		s = s.slice(colon + 1);
	}
	if (!/^[0-3]{3}$/.test(s)) return null;
	const cell = index(+s[0], +s[1], +s[2]);
	return isPlayable(variant, pane, cell) ? { pane, cell } : null;
}
