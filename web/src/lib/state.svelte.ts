// App-wide state: the login and the player's display settings.
import type { NotationSystem } from '$lib/engine/notation';
import type { UserDto } from '$lib/api/types';

const TOKEN_KEY = 'cube4.token';
const USER_KEY = 'cube4.user';
const NOTATION_KEY = 'cube4.notation';

function read(key: string): string | null {
	try {
		return localStorage.getItem(key);
	} catch {
		return null;
	}
}

function write(key: string, value: string | null) {
	try {
		if (value === null) localStorage.removeItem(key);
		else localStorage.setItem(key, value);
	} catch {
		/* storage unavailable: keep it in memory only */
	}
}

class Auth {
	token = $state<string | null>(read(TOKEN_KEY));
	user = $state<UserDto | null>(JSON.parse(read(USER_KEY) ?? 'null'));

	get loggedIn() {
		return this.token !== null && this.user !== null;
	}

	login(token: string, user: UserDto) {
		this.token = token;
		this.user = user;
		write(TOKEN_KEY, token);
		write(USER_KEY, JSON.stringify(user));
	}

	logout() {
		this.token = null;
		this.user = null;
		write(TOKEN_KEY, null);
		write(USER_KEY, null);
	}
}

class Settings {
	/** Cube4 only: Metric (xyz, bottom-left) or Imperial (old paper zxy, top-left). */
	notation = $state<NotationSystem>((read(NOTATION_KEY) as NotationSystem) === 'imperial' ? 'imperial' : 'metric');

	setNotation(n: NotationSystem) {
		this.notation = n;
		write(NOTATION_KEY, n);
	}
}

/** Bumped whenever stats may have changed (a game ended), so the sidebar reloads. */
class StatsVersion {
	value = $state(0);
	bump() {
		this.value++;
	}
}

export const auth = new Auth();
export const settings = new Settings();
export const statsVersion = new StatsVersion();

export const PLAYER_NAMES = ['X', 'O', 'Δ'] as const;
