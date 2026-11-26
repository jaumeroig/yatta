import { test } from 'node:test';
import assert from 'node:assert/strict';
import { calculateGesture, minuteAt, neighborPreview, positionInterval } from '../../Yatta.App/wwwroot/js/day-schedule.js';

test('a shortened axis maps pointer positions to wall-clock minutes', () => {
    const range = { start: 420, end: 1140 };
    const rect = { top: 100, height: 960 };
    assert.equal(minuteAt(100, rect, range), 420);
    assert.equal(minuteAt(340, rect, range), 600);
    assert.equal(minuteAt(1060, rect, range), 1140);
    assert.equal(calculateGesture('move', { start: 420, end: 480 }, -5, range), null);
    assert.deepEqual(calculateGesture('end', { start: 1080, end: 1135 }, 5, range), { start: 1080, end: 1140 });
});

test('overlays clip to the visible hours', () => {
    const node = { style: {} };
    const range = { start: 420, end: 1140 };
    positionInterval(node, { start: 360, end: 600 }, range);
    assert.deepEqual(node, { hidden: false, style: { top: '0%', height: '25%' } });
    positionInterval(node, { start: 1140, end: 1200 }, range);
    assert.equal(node.hidden, true);
});

test('move snaps to five minutes while preserving duration and fractional seconds', () => {
    const result = calculateGesture('move', { start: 482.25, end: 543.5 }, 5);
    assert.deepEqual(result, { start: 485, end: 546.25 });
    assert.equal(result.end - result.start, 61.25);
});

test('edge adjustments preserve the unchanged time', () => {
    assert.deepEqual(calculateGesture('start', { start: 480, end: 540.25 }, 8), { start: 490, end: 540.25 });
    assert.deepEqual(calculateGesture('end', { start: 480.25, end: 540 }, -8), { start: 480.25, end: 530 });
});

test('invalid and cross-day gestures are rejected', () => {
    assert.equal(calculateGesture('move', { start: 5, end: 20 }, -10), null);
    assert.equal(calculateGesture('end', { start: 480, end: 540 }, -80), null);
    assert.equal(calculateGesture('move', { start: 1380, end: 1430 }, 20), null);
});

test('neighbor preview follows only a shared or crossed boundary', () => {
    const a = { id: 'a', start: 480, end: 600 };
    const b = { id: 'b', start: 600, end: 720 };
    assert.equal(neighborPreview('end', a, { start: 480, end: 570 }, [a, b]).start, 570);
    const separated = { ...b, start: 660 };
    assert.equal(neighborPreview('end', a, { start: 480, end: 630 }, [a, separated]), null);
    assert.equal(neighborPreview('end', a, { start: 480, end: 690 }, [a, separated]).start, 690);
    assert.equal(neighborPreview('end', a, { start: 480, end: 630 }, [a, { ...b, active: true }]), null);
    assert.equal(neighborPreview('move', a, { start: 500, end: 620 }, [a, b]), null);
});
