<script lang="ts">
	import '../app.css';
	import { goto } from '$app/navigation';
	import { page } from '$app/state';
	import StatsSidebar from '$lib/components/StatsSidebar.svelte';
	import { auth, settings } from '$lib/state.svelte';

	let { children } = $props();

	const onLogin = $derived(page.url.pathname === '/login');

	$effect(() => {
		if (!auth.loggedIn && !onLogin) goto('/login');
	});

	const nav = [
		{ href: '/', label: 'Lobby' },
		{ href: '/local/cube4', label: 'Local game', match: '/local' },
		{ href: '/sandbox/tesseract', label: 'Sandbox', match: '/sandbox' },
		{ href: '/history', label: 'History' }
	];

	const current = (item: (typeof nav)[number]) =>
		item.match ? page.url.pathname.startsWith(item.match) : page.url.pathname === item.href;

	function logout() {
		auth.logout();
		goto('/login');
	}
</script>

{#if onLogin}
	{@render children()}
{:else if auth.loggedIn}
	<header>
		<a class="logo" href="/" aria-label="Cube4 lobby">
			<svg viewBox="0 0 40 24" width="40" height="24" aria-hidden="true">
				{#each [0, 1, 2, 3] as i (i)}
					<rect x={i * 9 + 1} y={1 + (3 - i) * 2} width="12" height="12" fill="var(--paper-raised)" stroke="var(--ink)" stroke-width="1.4" />
				{/each}
			</svg>
			<span>cube4</span>
		</a>
		<nav aria-label="Main">
			{#each nav as item (item.href)}
				<a href={item.href} aria-current={current(item) ? 'page' : undefined}>{item.label}</a>
			{/each}
		</nav>
		<div class="right">
			<div class="seg" role="group" aria-label="Cube4 notation">
				<button
					aria-pressed={settings.notation === 'metric'}
					title="Coordinates as xyz, origin bottom-left"
					onclick={() => settings.setNotation('metric')}>Metric</button
				>
				<button
					aria-pressed={settings.notation === 'imperial'}
					title="The old paper notation: zxy, origin top-left (Cube4 only)"
					onclick={() => settings.setNotation('imperial')}>Imperial</button
				>
			</div>
			<span class="user">{auth.user?.username}</span>
			<button class="quiet" onclick={logout}>Log out</button>
		</div>
	</header>

	<div class="shell">
		<main>
			{@render children()}
		</main>
		<StatsSidebar />
	</div>
{/if}

<style>
	header {
		display: flex;
		flex-wrap: wrap;
		align-items: center;
		gap: 0.75rem 1.5rem;
		padding: 0.6rem 1.25rem;
		background: var(--paper-raised);
		border-bottom: 1.5px solid var(--ink);
	}

	.logo {
		display: flex;
		align-items: center;
		gap: 0.5rem;
		color: var(--ink);
		text-decoration: none;
		font-weight: 800;
		font-size: var(--step-1);
		font-stretch: 75%;
		letter-spacing: -0.01em;
	}

	nav {
		display: flex;
		flex-wrap: wrap;
		gap: 0.25rem;
	}

	nav a {
		color: var(--ink-soft);
		text-decoration: none;
		font-weight: 600;
		padding: 0.3rem 0.6rem;
		border-radius: var(--radius);
	}

	nav a:hover {
		color: var(--ink);
	}

	nav a[aria-current='page'] {
		color: var(--ink);
		box-shadow: inset 0 -2px 0 var(--ink);
		border-radius: 0;
	}

	.right {
		margin-left: auto;
		display: flex;
		align-items: center;
		gap: 0.75rem;
	}

	.right .seg button {
		font-size: var(--step--1);
		padding: 0.25rem 0.6rem;
	}

	.user {
		font-weight: 650;
	}

	.shell {
		display: grid;
		grid-template-columns: minmax(0, 1fr) 260px;
		gap: 1.25rem;
		padding: 1.25rem;
		align-items: start;
		max-width: 1680px;
		margin: 0 auto;
	}

	main {
		min-width: 0;
	}

	@media (max-width: 900px) {
		.shell {
			grid-template-columns: 1fr;
		}
	}
</style>
