<script lang="ts">
	// A player's mark, drawn like a marker stroke: X, O or Δ.
	let { player, size = 22, faded = false }: { player: number; size?: number; faded?: boolean } = $props();
	const color = $derived(['var(--x)', 'var(--o)', 'var(--d)'][player] ?? 'var(--ink)');
</script>

<svg
	viewBox="0 0 24 24"
	width={size}
	height={size}
	style:opacity={faded ? 0.3 : 1}
	aria-hidden="true"
	fill="none"
	stroke={color}
	stroke-width="2.8"
	stroke-linecap="round"
	stroke-linejoin="round"
>
	{#if player === 0}
		<path d="M6.5 6.5 17.5 17.5M17.5 6.5 6.5 17.5" />
	{:else if player === 1}
		<circle cx="12" cy="12" r="6.2" />
	{:else if player === 2}
		<path d="M12 5.2 18.8 17.6H5.2Z" />
	{/if}
</svg>
