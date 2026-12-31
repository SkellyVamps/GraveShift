// SPDX-License-Identifier: AGPL-3.0-or-later AND CC-BY-SA-4.0

/**
 * The hand-drawn letters of our logo (Resources/Textures/Logo/logo.svg, CC-BY-SA-4.0). Each one is a line on a grid 4 wide and 6 high;
 * the stroke is one unit thick.
 */
const letters: Record<string, { d: string; width: number }> = {
  G: { d: 'M4,1L3,0H1L0,1V5L1,6H3L4,5V3.3H2.4', width: 4 },
  R: { d: 'M0,6V0H3L4,1V2.2L3,3.2H0M3,3.2L4,4.2V6', width: 4 },
  A: { d: 'M0,6V1L1,0H3L4,1V6M0,3.7H4', width: 4 },
  V: { d: 'M0,0V3.8L2,6L4,3.8V0', width: 4 },
  E: { d: 'M3.6,0H0V6H3.6M0,3H3', width: 3.6 },
  D: { d: 'M0,0H3L4,1V5L3,6H0Z', width: 4 },
  S: { d: 'M4,1L3,0H1L0,1V2L1,3H3L4,4V5L3,6H1L0,5', width: 4 },
  H: { d: 'M0,0V6M4,0V6M0,3H4', width: 4 },
  I: { d: 'M0,0V6', width: 0 },
  F: { d: 'M3.6,0H0V6M0,3H3', width: 3.6 },
  T: { d: 'M0,0H4M2,0V6', width: 4 },
};

const gap = 1.75;

/** Places a word on one line, beginning at `x`. `end` is where the next letter would begin. */
export function setWord(word: string, x: number) {
  const placed = [...word].map((letter) => {
    const { d, width } = letters[letter];
    const glyph = { d, x };
    x += width + gap;
    return glyph;
  });
  return { placed, end: x };
}
