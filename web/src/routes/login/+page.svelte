<script lang="ts">
	import { goto } from '$app/navigation';
	import { api, ApiFailure, messageOf } from '$lib/api/client';
	import type { AuthResponse } from '$lib/api/types';
	import { auth } from '$lib/state.svelte';

	let mode = $state<'login' | 'register'>('login');
	let username = $state('');
	let password = $state('');
	let confirm = $state('');
	let error = $state<string | null>(null);
	let busy = $state(false);
	let passwordInput: HTMLInputElement;

	$effect(() => {
		if (auth.loggedIn) goto('/');
	});

	async function submit(e: SubmitEvent) {
		e.preventDefault();
		error = null;
		if (mode === 'register' && password !== confirm) {
			error = 'The two passwords don’t match.';
			return;
		}
		busy = true;
		try {
			const res = await api.post<AuthResponse>(mode === 'login' ? '/api/auth/login' : '/api/auth/register', {
				username,
				password: password || undefined
			});
			auth.login(res.token, res.user);
			goto('/');
		} catch (err) {
			error = messageOf(err);
			if (err instanceof ApiFailure && err.code === 'password_required') passwordInput?.focus();
		} finally {
			busy = false;
		}
	}
</script>

<svelte:head><title>Log in · Cube4</title></svelte:head>

<div class="wrap">
	<section class="intro">
		<svg viewBox="0 0 220 120" class="art" aria-hidden="true">
			{#each [0, 1, 2, 3] as g (g)}
				<g transform={`translate(${g * 52 + 4} ${4 + (3 - g) * 6})`}>
					<rect width="48" height="48" fill="var(--paper-raised)" stroke="var(--ink)" stroke-width="1.5" />
					{#each [12, 24, 36] as t (t)}
						<path d={`M${t} 0V48M0 ${t}H48`} stroke="var(--rule-strong)" stroke-width="1" />
					{/each}
				</g>
			{/each}
			<path d="M9 33l6 6M15 33l-6 6" stroke="var(--x)" stroke-width="2.4" stroke-linecap="round" />
			<path d="M73 21l6 6M79 21l-6 6" stroke="var(--x)" stroke-width="2.4" stroke-linecap="round" />
			<path d="M137 9l6 6M143 9l-6 6" stroke="var(--x)" stroke-width="2.4" stroke-linecap="round" />
			<circle cx="80" cy="46" r="3.6" fill="none" stroke="var(--o)" stroke-width="2.4" />
			<circle cx="196" cy="22" r="3.6" fill="none" stroke="var(--o)" stroke-width="2.4" />
			<path d="M154 44l4 7h-8z" fill="none" stroke="var(--d)" stroke-width="2.2" stroke-linejoin="round" />
		</svg>
		<h1>Four in a row, three players, one cube.</h1>
		<p class="muted">
			Cube4 is 3D tic-tac-toe on a 4×4×4 cube. TTTesseract adds diagonal panes where a cell belongs to whoever holds
			most of its copies.
		</p>
	</section>

	<form class="panel" onsubmit={submit}>
		<div class="seg" role="group" aria-label="Log in or register">
			<button type="button" aria-pressed={mode === 'login'} onclick={() => (mode = 'login')}>Log in</button>
			<button type="button" aria-pressed={mode === 'register'} onclick={() => (mode = 'register')}>Create account</button>
		</div>

		<label class="field">
			Username
			<input bind:value={username} autocomplete="username" required minlength="3" maxlength="20" />
		</label>
		<label class="field">
			Password
			<input
				bind:this={passwordInput}
				bind:value={password}
				type="password"
				autocomplete={mode === 'login' ? 'current-password' : 'new-password'}
			/>
		</label>
		{#if mode === 'register'}
			<label class="field">
				Repeat password
				<input bind:value={confirm} type="password" autocomplete="new-password" />
			</label>
			<p class="muted small">Usernames: 3–20 letters, digits, _ or -. Passwords: 8–64 characters.</p>
		{/if}

		{#if error}<p class="error" role="alert">{error}</p>{/if}

		<button class="primary" type="submit" disabled={busy}>
			{mode === 'login' ? 'Log in' : 'Create account'}
		</button>
	</form>
</div>

<style>
	.wrap {
		min-height: 100vh;
		display: grid;
		grid-template-columns: minmax(0, 1.1fr) minmax(300px, 380px);
		gap: 3rem;
		align-items: center;
		max-width: 1000px;
		margin: 0 auto;
		padding: 2rem 1.5rem;
	}

	.intro {
		display: grid;
		gap: 1rem;
		max-width: 34rem;
	}

	.art {
		width: min(100%, 360px);
		height: auto;
	}

	h1 {
		font-size: clamp(2rem, 4vw, 3rem);
		font-stretch: 75%;
	}

	form {
		display: grid;
		gap: 0.9rem;
		padding: 1.5rem;
	}

	form .seg {
		justify-self: start;
	}

	@media (max-width: 760px) {
		.wrap {
			grid-template-columns: 1fr;
			gap: 1.5rem;
		}
	}
</style>
