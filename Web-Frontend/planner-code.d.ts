export type Cell = [row: number, col: number, type: number, grade: number, ref: string | number, value: number];
export interface PlannerBoard {
  n: number;
  deity: string;
  cells: Cell[];
}
export interface PlannerData {
  v: number;
  boards: PlannerBoard[];
  stats: Record<string, { n?: Record<string, string>; p?: number }>;
  skills: Record<string, { n?: Record<string, string>; i: string | null }>;
  active: number[];
  stigma: number[];
}
export interface Plan {
  cls: string;
  boards: Map<number, Set<number>>;
  stones: Map<number, number[]>;
  stigmas: Map<number, number>;
}
export const PLAN_VERSION: number;
export const GRID: number;
export const BOARD_COUNT: number;
export const CLASS_SLUGS: string[];
export const STONE_SLOTS: number;
export const STONE_KINDS: number;
export const STIGMA_EFFECT_LEVELS: number[];
export const OBSERVED_CAPS: { shared: number; boards: Record<number, number>; total: number };
export function budgetGroup(boardNumber: number): number;
export function cellIndex(row: number, col: number): number;
export function encodeBits(indexes: Iterable<number>): string;
export function decodeBits(text: string): Set<number> | null;
export function emptyPlan(cls: string): Plan;
export function encodePlan(plan: Plan): string;
export function codeClass(code: string): string | null;
export function decodePlan(code: string): Plan | null;
export function boardCells(board: PlannerBoard): Map<number, Cell>;
export const NEIGHBOURS: number[][];
export function startIndex(cells: Map<number, Cell>): number;
export function reachable(cells: Map<number, Cell>, on: Set<number>): Set<number>;
export function canActivate(cells: Map<number, Cell>, on: Set<number>, index: number): boolean;
export function canDeactivate(cells: Map<number, Cell>, on: Set<number>, index: number): boolean;
export function normalizePlan(plan: Plan, data: PlannerData): Plan;
export function cellPoints(cell: Cell): number;
export function pointSummary(plan: Plan, data: PlannerData): { perBoard: Record<number, number>; shared: number; total: number; caps: typeof OBSERVED_CAPS; over: boolean };
export function bonusTotals(plan: Plan, data: PlannerData): { stats: Map<string, number>; skills: Map<number, number> };
export function stigmaEffectsUnlocked(level: number): number;
export function setStone(stones: number[] | undefined, slot: number, stone: number): number[];
