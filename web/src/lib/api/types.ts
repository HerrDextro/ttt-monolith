// Shapes of the API's JSON (see /openapi/v1.json). Kept by hand to stay dependency-free.
import type { Pane, Variant } from '$lib/engine/geometry';

export interface ApiError {
	type: string;
	title: string;
	status: number;
	code: string;
}

export interface UserDto {
	id: number;
	username: string;
}

export interface AuthResponse {
	token: string;
	expiresAt: string;
	user: UserDto;
}

export interface VariantStats {
	games: number;
	wins: number;
	seconds: number;
	losses: number;
	draws: number;
	winRate: number;
	rating: number;
	rank?: number;
}

export interface MeResponse {
	user: UserDto;
	cube4: VariantStats;
	tesseract: VariantStats;
}

export interface GameSummary {
	code: string;
	name: string;
	variant: Variant;
	state: RoomState;
	players: string[];
}

export interface MyGamesResponse {
	active?: GameSummary;
	adjourned: GameSummary[];
}

export interface CreateRoomResponse {
	code: string;
}

export interface RoomListItem {
	code: string;
	name: string;
	variant: Variant;
	seats: number;
	players: string[];
	createdAt: string;
}

export type RoomState = 'waiting' | 'playing' | 'adjourned' | 'finished' | 'abandoned' | 'closed';
export type SeatStatus = 'online' | 'disconnected' | 'offline' | 'bot';

export interface SeatDto {
	seat: number;
	userId?: number;
	name: string;
	botId?: string;
	status: SeatStatus;
	graceEndsAt?: string;
}

export interface MoveDto {
	n: number;
	seat: number;
	pane: Pane;
	cell: number;
}

export interface AdjournDto {
	proposedBy: number;
	accepted: number[];
	expiresAt: string;
}

export interface SeatResultDto {
	seat: number;
	placement?: number;
	result: 'win' | 'second' | 'loss' | 'draw' | 'abandoned' | 'no_result';
	ratingBefore?: number;
	ratingAfter?: number;
}

export interface ResultDto {
	outcome: 'win' | 'draw' | 'abandoned' | 'expired';
	cleanWin: boolean;
	lineHolders: number[];
	winningLines: number[][];
	seats: SeatResultDto[];
}

export interface RoomSnapshot {
	code: string;
	name: string;
	variant: Variant;
	visibility: 'public' | 'private';
	state: RoomState;
	rated: boolean;
	createdBy: number;
	turnSeat?: number;
	seats: SeatDto[];
	moves: MoveDto[];
	adjourn?: AdjournDto;
	result?: ResultDto;
	createdAt: string;
	endedAt?: string;
}

export interface MoveEvent {
	move: MoveDto;
	turnSeat?: number;
}

export interface HistorySeat {
	seat: number;
	name: string;
	botId?: string;
	placement?: number;
	result?: SeatResultDto['result'];
}

export interface HistoryItem {
	code: string;
	name: string;
	variant: Variant;
	state: RoomState;
	endedAt?: string;
	moves: number;
	seats: HistorySeat[];
}

export interface AiModel {
	id: string;
	name: string;
	variants: Variant[];
}

export interface AiMoveResponse {
	pane: Pane;
	cell: number;
	notation: string;
}
