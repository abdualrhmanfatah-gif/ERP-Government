#!/usr/bin/env node
// Gate: prevents typography token misuse from entering the frontend.
//
// Rules (documented in docs/ui-patterns.md § Typography):
//   R1 hard-coded value — text-[13px], font-[650], leading-[1.4]; arbitrary
//      var(...) references are allowed because they still resolve to a token.
//   R2 line-height override — a semantic role (text-headline/body/label-*) plus
//      any leading-* utility in the same class string.
//   R3 weight override — a semantic role plus any font-<weight> utility in the
//      same class string; the role already owns its weight.
//   R4 size conflict — a semantic role plus a primitive text size (text-xs,
//      text-sm, …) in the same class string.
//
// Escape hatch: `typography-exception: <reason>` on the offending line keeps a
// reviewed, documented exception visible instead of failing the gate.
//
// Run from src/Web/ClientApp via `npm run design:typography` (also part of
// `npm run design:check`).
//
// Primitive usage without a semantic role (e.g. `text-sm`, `font-medium`) is not
// a violation by itself — see docs/ui-patterns.md § Typography.

import { readFileSync, readdirSync, statSync } from 'node:fs';
import { join, relative } from 'node:path';

const cwd = process.cwd();
const srcDir = join(cwd, 'src');

const ROLE = /\btext-(?:headline-(?:sm|md|lg)|body-(?:sm|md|lg)|label-(?:sm|md|lg))\b/;
const WEIGHT =
  /\bfont-(?:thin|extralight|light|normal|medium|semibold|bold|extrabold|black)\b/;
const LEADING = /\bleading-(?:none|tight|snug|normal|relaxed|loose)\b|\bleading-\[[^\]]+\]/;
const PRIMITIVE_SIZE = /\btext-(?:xs|sm|base|lg|xl|2xl|3xl|4xl|5xl|6xl)\b/;
const LENGTH_UNIT = /(?:rem|px|em|%|pt|vh|vw|ch|ex)\b/;

const ARBITRARY_PATTERNS = [
  { utility: 'text', rule: 'hard-coded-value', regex: /\btext-\[([^\]]+)\]/g, isViolation: isFontSizeValue },
  { utility: 'font', rule: 'hard-coded-value', regex: /\bfont-\[([^\]]+)\]/g, isViolation: isRawValue },
  { utility: 'leading', rule: 'hard-coded-value', regex: /\bleading-\[([^\]]+)\]/g, isViolation: isRawValue },
];

function isFontSizeValue(value) {
  const inner = value.trim();
  return LENGTH_UNIT.test(inner) || /^(?:length|font-size)\s*:/.test(inner);
}

function isRawValue(value) {
  return !value.trim().startsWith('var(');
}

const STRINGS = /(["'`])((?:\\.|(?!\1)[\s\S])*?)\1/g;

function lineOf(text, index) {
  let line = 1;
  for (let i = 0; i < index; i += 1) {
    if (text.charCodeAt(i) === 10) line += 1;
  }
  return line;
}

function collectViolations(file) {
  const text = readFileSync(file, 'utf8');
  const rel = relative(cwd, file).replace(/\\/g, '/');
  const violations = [];
  const exemptLines = new Set();
  text.split(/\r?\n/).forEach((line, index) => {
    if (line.includes('typography-exception')) exemptLines.add(index + 1);
  });

  const push = (rule, detail, index) => {
    const line = lineOf(text, index);
    if (exemptLines.has(line)) return;
    violations.push({ file: rel, line, rule, detail });
  };

  for (const { rule, regex, isViolation } of ARBITRARY_PATTERNS) {
    regex.lastIndex = 0;
    for (const match of text.matchAll(regex)) {
      if (!isViolation(match[1])) continue;
      push(rule, match[0], match.index);
    }
  }

  STRINGS.lastIndex = 0;
  for (const match of text.matchAll(STRINGS)) {
    const segment = match[2];
    if (!ROLE.test(segment)) continue;
    if (LEADING.test(segment)) {
      push('role-line-height-override', segment.trim().slice(0, 120), match.index);
    }
    if (WEIGHT.test(segment)) {
      push('role-weight-override', segment.trim().slice(0, 120), match.index);
    }
    if (PRIMITIVE_SIZE.test(segment)) {
      push('role-size-conflict', segment.trim().slice(0, 120), match.index);
    }
  }

  return violations;
}

function walk(dir, files) {
  for (const entry of readdirSync(dir)) {
    if (entry === 'node_modules' || entry.startsWith('.')) continue;
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) {
      // design-system is generator infrastructure; it discusses utility names in
      // comments and is not component code.
      if (full === join(srcDir, 'design-system')) continue;
      walk(full, files);
    } else if (/\.(ts|tsx)$/.test(entry) && entry !== 'web-api-client.ts') {
      files.push(full);
    }
  }
}

const files = [];
walk(srcDir, files);

const violations = files.flatMap(collectViolations);

console.log(`typography check: ${files.length} files scanned, ${violations.length} violation(s)`);
for (const violation of violations) {
  console.log(`  ${violation.file}:${violation.line} [${violation.rule}] ${violation.detail}`);
}

if (violations.length > 0) {
  console.error(
    '\nFix by using a semantic role from docs/ui-patterns.md § Typography, or add a reviewed' +
      ' `typography-exception: <reason>` comment.'
  );
  process.exit(1);
}
