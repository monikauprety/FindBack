import { createHash, randomBytes } from 'node:crypto';
import { describe, expect, it } from 'vitest';
import { asciiToBase64, sha256Hex, solveChallenge } from '@shared/pow';

const nodeSha = (s: string) => createHash('sha256').update(s, 'utf8').digest('hex');

describe('shared proof-of-work client', () => {
  it('matches Node crypto SHA-256 for many lengths (incl. block boundaries)', () => {
    for (const len of [0, 1, 3, 55, 56, 57, 63, 64, 65, 119, 120, 200]) {
      const s = 'a'.repeat(len);
      expect(sha256Hex(s)).toBe(nodeSha(s));
    }
    const salt = randomBytes(12).toString('hex') + '?expires=1893456000';
    for (let n = 0; n < 50; n++) expect(sha256Hex(salt + n)).toBe(nodeSha(salt + n));
  });

  it('rejects non-ASCII input instead of hashing it wrongly', () => {
    expect(() => sha256Hex('café')).toThrow();
  });

  it('base64-encodes like Buffer', () => {
    for (const s of ['', 'a', 'ab', 'abc', '{"number":42,"salt":"x?expires=1"}']) {
      expect(asciiToBase64(s)).toBe(Buffer.from(s).toString('base64'));
    }
  });

  it('finds the secret number and produces the header the API expects', async () => {
    const salt = randomBytes(12).toString('hex') + '?expires=1893456000';
    const secret = 1234;
    const challenge = { algorithm: 'SHA-256', challenge: nodeSha(salt + secret), maxNumber: 5000, salt, signature: 'sig' };
    const header = await solveChallenge(challenge, 500);
    const decoded = JSON.parse(Buffer.from(header, 'base64').toString('utf8'));
    expect(decoded).toEqual({ algorithm: 'SHA-256', challenge: challenge.challenge, number: secret, salt, signature: 'sig' });
  });

  it('fails cleanly when the number is out of range', async () => {
    const challenge = { algorithm: 'SHA-256', challenge: nodeSha('x' + 999), maxNumber: 10, salt: 'x', signature: 's' };
    await expect(solveChallenge(challenge)).rejects.toThrow(/security check/);
  });
});
