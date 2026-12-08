<script lang="ts">
	import type { PaneLayout, Variant } from '$lib/engine/geometry';
	import { isHot } from '$lib/engine/geometry';
	import type { Move, Position } from '$lib/engine/game';
	import { settings } from '$lib/state.svelte';
	import Mark from './Mark.svelte';

	let {
		layout,
		variant,
		position,
		tick,
		canPlay = false,
		editable = false,
		nextPlayer = null,
		focusCell = null,
		winning = new Set<number>(),
		threats = new Map<string, number[]>(),
		lastMove = null,
		onPick,
		onHover
	}: {
		layout: PaneLayout;
		variant: Variant;
		position: Position;
		tick: number;
		canPlay?: boolean;
		/** Sandbox: every square is clickable, taken or not. */
		editable?: boolean;
		nextPlayer?: number | null;
		focusCell?: number | null;
		winning?: Set<number>;
		threats?: Map<string, number[]>;
		lastMove?: Move | null;
		onPick?: (m: Move) => void;
		onHover?: (cell: number | null) => void;
	} = $props();

	const WASH = ['var(--x-wash)', 'var(--o-wash)', 'var(--d-wash)'];
	const INK = ['var(--x)', 'var(--o)', 'var(--d)'];

	const isLayer = $derived(layout.pane === 'L');
	const imperial = $derived(variant === 'cube4' && settings.notation === 'imperial');
	const z = $derived(isLayer ? layout.cellAt(0, 0) >> 4 : 0);

	const title = $derived(isLayer ? (imperial ? `Grid ${z}` : `Layer ${z + 1}`) : layout.label);
	const sub = $derived(
		isLayer
			? imperial
				? z === 0
					? 'front'
					: z === 3
						? 'back'
						: ''
				: z === 0
					? 'bottom'
					: z === 3
						? 'top'
						: ''
			: ''
	);
	const rowAxis = $derived(isLayer && imperial ? 'y ↓' : `${layout.rowAxis} ↑`);

	const squares = $derived.by(() => {
		void tick;
		const out = [];
		for (let r = 0; r < 4; r++)
			for (let c = 0; c < 4; c++) {
				const cell = layout.cellAt(r, c);
				const mark = position.markAt(layout.pane, cell);
				const owner = position.owner(cell);
				const counts = position.countsFor(cell);
				out.push({
					key: `${layout.pane}:${cell}`,
					cell,
					mark,
					owner,
					counts,
					lost: mark >= 0 && owner >= 0 && owner !== mark,
					hot: variant === 'tesseract' && isHot(cell)
				});
			}
		return out;
	});

	function background(owner: number, counts: number[]) {
		if (!isLayer) return '';
		if (owner >= 0) return WASH[owner];
		if (owner === -2)
			return `repeating-linear-gradient(135deg, ${counts.map((p, i) => `${WASH[p]} ${i * 6}px ${(i + 1) * 6}px`).join(', ')})`;
		return '';
	}

	function dot(owner: number, counts: number[]) {
		if (owner >= 0) return INK[owner];
		if (owner === -2) return `conic-gradient(${counts.map((p, i) => `${INK[p]} ${i * 120}deg ${(i + 1) * 120}deg`).join(', ')})`;
		return '';
	}
</script>

<div class="grid-block">
	<div class="name">
		<span>{title}</span>
		{#if sub}<span class="muted small">{sub}</span>{/if}
	</div>
	<div class="grid" role="grid" aria-label={title}>
		{#each squares as s (s.key)}
			{@const threat = threats.get(s.key)}
			<button
				class="sq"
				class:focus={focusCell === s.cell}
				class:win={isLayer && winning.has(s.cell)}
				class:last={lastMove?.pane === layout.pane && lastMove?.cell === s.cell}
				class:open={editable || (canPlay && s.mark < 0)}
				style:background={background(s.owner, s.counts)}
				disabled={!editable && (!canPlay || s.mark >= 0)}
				aria-label={`${title} square ${s.cell}${s.mark >= 0 ? ', taken' : ''}`}
				onclick={() => onPick?.({ pane: layout.pane, cell: s.cell })}
				onpointerenter={() => onHover?.(s.cell)}
				onpointerleave={() => onHover?.(null)}
				onfocus={() => onHover?.(s.cell)}
				onblur={() => onHover?.(null)}
			>
				{#if s.mark >= 0}
					<Mark player={s.mark} faded={s.lost} />
				{:else if (canPlay || editable) && nextPlayer !== null && nextPlayer >= 0}
					<span class="preview"><Mark player={nextPlayer} /></span>
				{/if}
				{#if !isLayer && s.owner !== -1}
					<span class="dot" style:background={dot(s.owner, s.counts)}></span>
				{/if}
				{#if s.hot}<span class="hot" title="Hot cell: 4 copies">◆</span>{/if}
				{#if threat}
					<span class="threat">
						{#each threat as p (p)}<i style:background={INK[p]}></i>{/each}
					</span>
				{/if}
			</button>
		{/each}
	</div>
	<div class="axes muted small"><span>{layout.colAxis} →</span><span>{rowAxis}</span></div>
</div>

<style>
	.grid-block {
		display: grid;
		gap: 0.3rem;
	}

	.name {
		display: flex;
		justify-content: space-between;
		align-items: baseline;
		font-weight: 650;
		font-size: var(--step--1);
	}

	.grid {
		display: grid;
		grid-template-columns: repeat(4, var(--sq, 31px));
		grid-auto-rows: var(--sq, 31px);
		border: 1.5px solid var(--ink);
		background: #fff;
	}

	.sq {
		position: relative;
		padding: 0;
		border: 0;
		border-radius: 0;
		border-right: 1px solid var(--rule-strong);
		border-bottom: 1px solid var(--rule-strong);
		background: transparent;
		display: grid;
		place-items: center;
		cursor: default;
	}

	.sq:nth-child(4n) {
		border-right: 0;
	}

	.sq:nth-last-child(-n + 4) {
		border-bottom: 0;
	}

	.sq:disabled {
		opacity: 1;
	}

	.sq.open {
		cursor: pointer;
	}

	.sq.open:hover {
		background-color: color-mix(in srgb, var(--ink) 7%, transparent) !important;
	}

	.preview {
		opacity: 0;
		line-height: 0;
	}

	.sq.open:hover .preview,
	.sq.open:focus-visible .preview {
		opacity: 0.35;
	}

	.sq.focus {
		box-shadow: inset 0 0 0 2px var(--ink);
	}

	.sq.last::after {
		content: '';
		position: absolute;
		inset: 3px;
		border: 1.5px dashed var(--ink-soft);
		pointer-events: none;
	}

	.sq.win {
		box-shadow: inset 0 0 0 3px var(--ink);
	}

	.dot {
		position: absolute;
		top: 3px;
		right: 3px;
		width: 7px;
		height: 7px;
		border-radius: 50%;
	}

	.hot {
		position: absolute;
		left: 2px;
		top: 0;
		font-size: 8px;
		color: var(--ink-faint);
		line-height: 1.2;
	}

	.threat {
		position: absolute;
		bottom: 2px;
		left: 2px;
		display: flex;
		gap: 2px;
	}

	.threat i {
		width: 6px;
		height: 6px;
		border-radius: 1px;
		display: block;
	}

	.axes {
		display: flex;
		justify-content: space-between;
	}
</style>
