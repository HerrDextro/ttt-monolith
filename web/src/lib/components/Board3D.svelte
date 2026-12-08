<script lang="ts">
	// 3D view of the cube, for looking only (moves are made on the 2D grids).
	// Ported from the TTTesseract prototype's canvas renderer. z is up: layer 1 is the bottom.
	import { onMount } from 'svelte';
	import { CELLS, DIAGONAL_LAYOUTS, PANE_GROUP, coord, type Variant } from '$lib/engine/geometry';
	import type { Position } from '$lib/engine/game';

	let {
		variant,
		position,
		tick,
		focusCell = null,
		winningLines = [],
		onFocus
	}: {
		variant: Variant;
		position: Position;
		tick: number;
		focusCell?: number | null;
		winningLines?: number[][];
		onFocus?: (cell: number | null) => void;
	} = $props();

	type View = 'spin' | 'iso' | 'top' | 'front' | 'side';
	const VIEWS: Record<Exclude<View, 'spin'>, [number, number]> = {
		iso: [-0.55, 0.42],
		top: [0, Math.PI / 2],
		front: [0, 0],
		side: [-Math.PI / 2, 0]
	};
	const VIEW_LABELS: [View, string][] = [
		['spin', 'Spin'],
		['iso', 'Angled'],
		['top', 'Top'],
		['front', 'Front'],
		['side', 'Side']
	];
	let view = $state<View>('spin');

	const INK = ['#d7263d', '#1f5fc9', '#c27a00'];
	const GROUP_INK: Record<string, string> = { top: '#5b6fa8', front: '#9a6a3a', side: '#4f8061' };

	let canvas: HTMLCanvasElement;
	let pinned = $state<number | null>(null);
	let hovered = $state<number | null>(null);

	const cam = { yaw: -0.55, pitch: 0.42, D: 12, ty: null as number | null, tp: null as number | null };
	let W = 0,
		H = 0,
		dpr = 1;
	let pos: { X: number; Y: number; d: number; k: number }[] = [];

	// Precomputed pane square geometry for TTTesseract.
	const paneSquares = DIAGONAL_LAYOUTS.flatMap((layout) => {
		const a = coord(layout.cellAt(0, 0)),
			b = coord(layout.cellAt(0, 1)),
			d = coord(layout.cellAt(1, 0));
		const u = [b.x - a.x, b.y - a.y, b.z - a.z];
		const v = [d.x - a.x, d.y - a.y, d.z - a.z];
		const out = [];
		for (let r = 0; r < 4; r++)
			for (let c = 0; c < 4; c++) out.push({ pane: layout.pane, group: PANE_GROUP[layout.pane], cell: layout.cellAt(r, c), u, v });
		return out;
	});

	function selectView(v: View) {
		view = v;
		if (v === 'spin') {
			cam.ty = Math.abs(cam.pitch) > 1.2 ? cam.yaw : null;
			cam.tp = Math.abs(cam.pitch) > 1.2 ? 0.42 : null;
		} else {
			[cam.ty, cam.tp] = VIEWS[v];
		}
	}

	const world = (cell: number): [number, number, number] => {
		const { x, y, z } = coord(cell);
		return [x - 1.5, y - 1.5, z - 1.5];
	};

	function proj(x: number, y: number, z: number) {
		const cy = Math.cos(cam.yaw),
			sy = Math.sin(cam.yaw),
			cp = Math.cos(cam.pitch),
			sp = Math.sin(cam.pitch);
		const x1 = x * cy - y * sy,
			y1 = x * sy + y * cy;
		const su = y1 * sp + z * cp,
			depth = y1 * cp - z * sp + cam.D;
		const f = Math.min(W, H) * 0.15 * cam.D,
			k = f / depth;
		return { X: W / 2 + x1 * k, Y: H / 2 - su * k, d: depth, k };
	}

	const alpha = (hex: string, a: number) => {
		const n = parseInt(hex.slice(1), 16);
		return `rgba(${(n >> 16) & 255},${(n >> 8) & 255},${n & 255},${a})`;
	};

	function glyph(ctx: CanvasRenderingContext2D, p: number, x: number, y: number, s: number, col: string, lw: number) {
		ctx.save();
		ctx.strokeStyle = col;
		ctx.lineWidth = lw;
		ctx.lineCap = 'round';
		ctx.lineJoin = 'round';
		ctx.beginPath();
		const h = s / 2;
		if (p === 0) {
			ctx.moveTo(x - h * 0.6, y - h * 0.6);
			ctx.lineTo(x + h * 0.6, y + h * 0.6);
			ctx.moveTo(x + h * 0.6, y - h * 0.6);
			ctx.lineTo(x - h * 0.6, y + h * 0.6);
		} else if (p === 1) {
			ctx.arc(x, y, h * 0.55, 0, Math.PI * 2);
		} else {
			ctx.moveTo(x, y - h * 0.62);
			ctx.lineTo(x + h * 0.6, y + h * 0.45);
			ctx.lineTo(x - h * 0.6, y + h * 0.45);
			ctx.closePath();
		}
		ctx.stroke();
		ctx.restore();
	}

	function draw() {
		const ctx = canvas.getContext('2d');
		if (!ctx) return;
		ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
		ctx.clearRect(0, 0, W, H);
		const focus = hovered ?? pinned ?? focusCell;
		const B = 2;

		// Frame of the cube.
		const cs = [];
		for (const x of [-B, B]) for (const y of [-B, B]) for (const z of [-B, B]) cs.push(proj(x, y, z));
		ctx.strokeStyle = 'rgba(38,43,39,.22)';
		ctx.lineWidth = 1;
		for (let i = 0; i < 8; i++)
			for (let j = i + 1; j < 8; j++) {
				const d = i ^ j;
				if (d === 1 || d === 2 || d === 4) {
					ctx.beginPath();
					ctx.moveTo(cs[i].X, cs[i].Y);
					ctx.lineTo(cs[j].X, cs[j].Y);
					ctx.stroke();
				}
			}

		// Layers.
		for (let z = 0; z < 4; z++) {
			const zc = z - 1.5;
			const q = [proj(-B, -B, zc), proj(B, -B, zc), proj(B, B, zc), proj(-B, B, zc)];
			ctx.beginPath();
			q.forEach((p, i) => (i ? ctx.lineTo(p.X, p.Y) : ctx.moveTo(p.X, p.Y)));
			ctx.closePath();
			ctx.fillStyle = 'rgba(157,178,154,.10)';
			ctx.fill();
			ctx.strokeStyle = 'rgba(86,97,90,.35)';
			ctx.stroke();
		}

		type Item = { t: 0; d: number; sq: (typeof paneSquares)[number]; pts: ReturnType<typeof proj>[] } | { t: 1; d: number; cell: number };
		const items: Item[] = [];
		if (variant === 'tesseract') {
			for (const sq of paneSquares) {
				const C = world(sq.cell),
					s = 0.47;
				const pts = [
					[-1, -1],
					[1, -1],
					[1, 1],
					[-1, 1]
				].map(([a, b]) =>
					proj(C[0] + (a * sq.u[0] + b * sq.v[0]) * s, C[1] + (a * sq.u[1] + b * sq.v[1]) * s, C[2] + (a * sq.u[2] + b * sq.v[2]) * s)
				);
				items.push({ t: 0, d: proj(...C).d, sq, pts });
			}
		}
		pos = [];
		for (let c = 0; c < CELLS; c++) {
			const P = proj(...world(c));
			pos[c] = P;
			items.push({ t: 1, d: P.d - 0.06, cell: c });
		}
		items.sort((a, b) => b.d - a.d);

		const winCells = new Set(winningLines.flat());
		for (const it of items) {
			if (it.t === 0) {
				const m = position.markAt(it.sq.pane, it.sq.cell);
				ctx.beginPath();
				it.pts.forEach((p, i) => (i ? ctx.lineTo(p.X, p.Y) : ctx.moveTo(p.X, p.Y)));
				ctx.closePath();
				ctx.fillStyle = m >= 0 ? alpha(INK[m], 0.45) : alpha(GROUP_INK[it.sq.group], 0.07);
				ctx.fill();
				ctx.strokeStyle = focus === it.sq.cell ? 'rgba(38,43,39,.8)' : alpha(GROUP_INK[it.sq.group], 0.3);
				ctx.lineWidth = focus === it.sq.cell ? 1.6 : 1;
				ctx.stroke();
			} else {
				const P = pos[it.cell];
				const owner = position.owner(it.cell);
				if (owner === -1) {
					ctx.beginPath();
					ctx.arc(P.X, P.Y, Math.max(1.8, 0.055 * P.k), 0, 7);
					ctx.fillStyle = 'rgba(38,43,39,.35)';
					ctx.fill();
				} else {
					const rad = 0.19 * P.k;
					if (winCells.has(it.cell)) {
						ctx.beginPath();
						ctx.arc(P.X, P.Y, rad + 4, 0, 7);
						ctx.strokeStyle = '#262b27';
						ctx.lineWidth = 2.5;
						ctx.stroke();
					}
					if (owner >= 0) {
						ctx.beginPath();
						ctx.arc(P.X, P.Y, rad, 0, 7);
						ctx.fillStyle = INK[owner];
						ctx.fill();
						glyph(ctx, owner, P.X, P.Y, rad * 1.5, '#f3f7f1', Math.max(1.4, rad * 0.22));
					} else {
						const set = position.countsFor(it.cell);
						set.forEach((p, i) => {
							ctx.beginPath();
							ctx.moveTo(P.X, P.Y);
							ctx.arc(P.X, P.Y, rad, -Math.PI / 2 + (i / set.length) * Math.PI * 2, -Math.PI / 2 + ((i + 1) / set.length) * Math.PI * 2);
							ctx.closePath();
							ctx.fillStyle = INK[p];
							ctx.fill();
						});
						ctx.save();
						ctx.setLineDash([2.5, 2.5]);
						ctx.beginPath();
						ctx.arc(P.X, P.Y, rad + 2.5, 0, 7);
						ctx.strokeStyle = 'rgba(38,43,39,.8)';
						ctx.lineWidth = 1.2;
						ctx.stroke();
						ctx.restore();
					}
				}
				if (focus === it.cell) {
					ctx.beginPath();
					ctx.arc(P.X, P.Y, Math.max(9, 0.26 * P.k), 0, 7);
					ctx.strokeStyle = '#262b27';
					ctx.lineWidth = 2;
					ctx.stroke();
				}
			}
		}

		for (const l of winningLines) {
			const a = pos[l[0]],
				b = pos[l[3]];
			ctx.save();
			ctx.lineCap = 'round';
			ctx.strokeStyle = 'rgba(38,43,39,.85)';
			ctx.lineWidth = 4;
			ctx.beginPath();
			ctx.moveTo(a.X, a.Y);
			ctx.lineTo(b.X, b.Y);
			ctx.stroke();
			ctx.restore();
		}
	}

	function hit(mx: number, my: number): number | null {
		let best: number | null = null,
			bd = 1e9;
		for (let c = 0; c < CELLS; c++) {
			const P = pos[c];
			if (!P) continue;
			const d = Math.hypot(P.X - mx, P.Y - my),
				lim = Math.max(10, 0.22 * P.k);
			if (d < lim) {
				const score = d + P.d * 0.5;
				if (score < bd) {
					bd = score;
					best = c;
				}
			}
		}
		return best;
	}

	onMount(() => {
		const reduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
		if (reduced) selectView('iso');
		const resize = () => {
			const r = canvas.getBoundingClientRect();
			dpr = window.devicePixelRatio || 1;
			W = r.width;
			H = r.height;
			canvas.width = Math.round(W * dpr);
			canvas.height = Math.round(H * dpr);
		};
		const ro = new ResizeObserver(resize);
		ro.observe(canvas);
		resize();

		let drag: { x: number; y: number; moved: boolean } | null = null;
		const down = (e: PointerEvent) => {
			drag = { x: e.clientX, y: e.clientY, moved: false };
			canvas.setPointerCapture(e.pointerId);
		};
		const move = (e: PointerEvent) => {
			const r = canvas.getBoundingClientRect();
			if (drag) {
				const dx = e.clientX - drag.x,
					dy = e.clientY - drag.y;
				if (!drag.moved && Math.hypot(dx, dy) > 3) {
					drag.moved = true;
					cam.ty = null;
					if (view !== 'spin') view = 'spin';
				}
				if (drag.moved) {
					cam.yaw += dx * 0.008;
					cam.pitch = Math.max(-Math.PI / 2, Math.min(Math.PI / 2, cam.pitch + dy * 0.008));
					drag.x = e.clientX;
					drag.y = e.clientY;
					return;
				}
			}
			const c = hit(e.clientX - r.left, e.clientY - r.top);
			if (c !== hovered) {
				hovered = c;
				onFocus?.(hovered ?? pinned);
			}
		};
		const up = (e: PointerEvent) => {
			if (drag && !drag.moved) {
				const r = canvas.getBoundingClientRect();
				const c = hit(e.clientX - r.left, e.clientY - r.top);
				pinned = c === null || c === pinned ? null : c;
				onFocus?.(pinned);
			}
			drag = null;
		};
		const leave = () => {
			if (!drag && hovered !== null) {
				hovered = null;
				onFocus?.(pinned);
			}
		};
		canvas.addEventListener('pointerdown', down);
		canvas.addEventListener('pointermove', move);
		canvas.addEventListener('pointerup', up);
		canvas.addEventListener('pointerleave', leave);

		let last = performance.now();
		let raf = 0;
		const frame = (t: number) => {
			const dt = Math.min(50, t - last);
			last = t;
			if (view === 'spin' && !drag && cam.ty === null && !reduced) cam.yaw += dt * 0.00022;
			if (cam.ty !== null && cam.tp !== null) {
				let dyaw = (cam.ty - cam.yaw) % (2 * Math.PI);
				if (dyaw > Math.PI) dyaw -= 2 * Math.PI;
				if (dyaw < -Math.PI) dyaw += 2 * Math.PI;
				const dp = cam.tp - cam.pitch;
				cam.yaw += dyaw * 0.12;
				cam.pitch += dp * 0.12;
				if (Math.abs(dyaw) < 0.0015 && Math.abs(dp) < 0.0015) {
					cam.yaw = cam.ty;
					cam.pitch = cam.tp;
					cam.ty = null;
					cam.tp = null;
				}
			}
			void tick;
			draw();
			raf = requestAnimationFrame(frame);
		};
		raf = requestAnimationFrame(frame);
		return () => {
			cancelAnimationFrame(raf);
			ro.disconnect();
		};
	});
</script>

<div class="stage">
	<canvas bind:this={canvas} aria-label="3D view of the cube. Drag to rotate, click a cell to highlight its squares."></canvas>
	<div class="views seg" role="group" aria-label="Camera">
		{#each VIEW_LABELS as [v, label] (v)}
			<button aria-pressed={view === v} onclick={() => selectView(v)}>{label}</button>
		{/each}
	</div>
</div>

<style>
	.stage {
		position: relative;
		background: var(--paper-raised);
		border: 1px solid var(--rule-strong);
		border-radius: var(--radius);
		overflow: hidden;
	}

	canvas {
		display: block;
		width: 100%;
		height: var(--h3d, 420px);
		cursor: grab;
		touch-action: none;
	}

	.views {
		position: absolute;
		top: 10px;
		left: 10px;
		background: var(--paper-raised);
	}

	.views button {
		font-size: var(--step--1);
		padding: 0.25rem 0.55rem;
	}
</style>
