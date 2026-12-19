import { describe, expect, it } from 'vitest';
import { DEPTH, GRID, REACH, SIGMA, centredOffset, pull } from './gridwarp';

describe('grid sag under the pointer', () => {
  it('leaves the point under the pointer and far-away lines in place', () => {
    expect(pull(0)).toBe(0);
    expect(pull(REACH)).toBeLessThan(0.01);
  });

  it('is a small, local detail: about 9 px at most, at one sigma', () => {
    expect(pull(SIGMA)).toBeCloseTo(DEPTH * SIGMA * Math.exp(-0.5), 5);
    expect(pull(SIGMA)).toBeLessThan(10);
    expect(pull(SIGMA / 2)).toBeLessThan(pull(SIGMA));
    expect(pull(SIGMA * 2)).toBeLessThan(pull(SIGMA));
  });

  it('never folds the grid: pulled positions keep their order along a line', () => {
    let previous = -Infinity;
    for (let r = 0; r <= REACH * 1.5; r += 0.25) {
      const moved = r - pull(r);
      expect(moved).toBeGreaterThan(previous);
      previous = moved;
    }
  });

  it('centres the grid so both edges of the board cut the outer cells evenly', () => {
    for (const size of [300, 358, 517, 640]) {
      const o = centredOffset(size);
      expect(o).toBeGreaterThanOrEqual(0);
      expect(o).toBeLessThan(GRID);
      const lastLine = o + Math.floor((size - o) / GRID) * GRID;
      expect(o).toBeCloseTo(size - lastLine, 6);
    }
  });
});
