// BbScheduler supplies the accessible time grid and overlap layout. Gesture resolution is
// independent of the grid's 30-minute rows, so five-minute snapping remains usable at this zoom.
const instances = new WeakMap();
const step = 5;
const snap = value => Math.round(value / step) * step;
const format = minutes => `${String(Math.floor(minutes / 60)).padStart(2, '0')}:${String(Math.floor(minutes % 60)).padStart(2, '0')}`;

export function minuteAt(y, rect, range) {
    const fraction = Math.max(0, Math.min(1, (y - rect.top) / rect.height));
    return range.start + fraction * (range.end - range.start);
}

export function positionInterval(node, interval, range) {
    const start = Math.max(interval.start, range.start);
    const end = Math.min(interval.end, range.end);
    const span = range.end - range.start;
    node.hidden = end <= start;
    node.style.top = `${(start - range.start) / span * 100}%`;
    node.style.height = `${Math.max(0, end - start) / span * 100}%`;
}

export function calculateGesture(action, original, delta, range = { start: 0, end: 1440 }) {
    let start = original.start;
    let end = original.end;
    if (action === 'move') {
        const duration = end - start;
        start = snap(start + delta);
        end = start + duration;
    } else if (action === 'start') start = snap(start + delta);
    else if (action === 'end') end = snap(end + delta);
    else return null;
    return start >= range.start && end <= range.end && end < 1440 && end > start ? { start, end } : null;
}

export function neighborPreview(action, record, change, records) {
    const ordered = [...records].sort((a, b) => a.start - b.start);
    const index = ordered.findIndex(r => r.id === record.id);
    const neighbor = action === 'start' ? ordered[index - 1] : action === 'end' ? ordered[index + 1] : null;
    if (!neighbor || neighbor.active) return null;
    if (action === 'start' && (neighbor.end === record.start || change.start < neighbor.end)) return { ...neighbor, end: change.start };
    if (action === 'end' && (neighbor.start === record.end || change.end > neighbor.start)) return { ...neighbor, start: change.end };
    return null;
}

export function update(root, dotnet, settings) {
    let instance = instances.get(root);
    if (!instance) {
        instance = initialize(root, dotnet);
        instances.set(root, instance);
    }
    instance.settings = settings;
    instance.decorate();
}

function initialize(root, dotnet) {
    let gesture = null;
    let pending = false;
    let frame = 0;
    let suppressUntil = 0;
    let initializedTrack = null;
    let menu = null;
    const instance = { settings: null, decorate, dispose };
    const lane = () => root.querySelector('[data-scheduler-lane]');
    const viewport = () => root.querySelector('[data-scheduler-scroll]');
    const unavailable = () => pending || instance.settings?.busy;
    const recordFor = card => instance.settings.records.find(r => r.id === card?.dataset.schedulerEvent);
    const visibleRange = () => ({ start: instance.settings.startHour * 60, end: instance.settings.endHour * 60 });
    const yMinute = (y, element) => minuteAt(y, element.getBoundingClientRect(), visibleRange());
    const slotMinute = slot => (Number(slot.dataset.schedulerSlot) - Date.parse(instance.settings.date + 'T00:00:00Z')) / 60000;

    function decorate() {
        const settings = instance.settings;
        const track = lane();
        if (!settings || !track || gesture) return;
        const scroll = viewport();
        const range = visibleRange();
        if (initializedTrack !== track) {
            initializedTrack = track;
            if (scroll) scroll.scrollTop = (settings.initialHour * 60 - range.start) / (range.end - range.start) * track.offsetHeight;
        }
        for (const card of root.querySelectorAll('[data-scheduler-event]')) {
            const record = recordFor(card);
            if (!record) continue;
            card.classList.add('schedule-record');
            card.classList.toggle('schedule-record-active', record.active);
            card.classList.toggle('schedule-record-fixed', !record.draggable);
            card.classList.toggle('schedule-record-short', record.end - record.start < 60);
            card.classList.toggle('schedule-record-compact', record.end - record.start < 30);
            card.style.setProperty('--activity-color', record.color);
            card.title = record.title;
            card.setAttribute('aria-label', record.title);
            card.setAttribute('aria-keyshortcuts', 'Enter Delete');
        }
        for (const slot of root.querySelectorAll('[data-scheduler-slot]')) {
            const minute = slotMinute(slot);
            slot.setAttribute('aria-label', `${settings.create}: ${format(minute)}`);
        }
        track.querySelectorAll(':scope > [data-schedule-decoration]').forEach(n => n.remove());
        for (const gap of settings.gaps) {
            const node = document.createElement('span');
            node.dataset.scheduleDecoration = 'gap';
            node.className = 'schedule-gap';
            positionInterval(node, gap, range);
            node.setAttribute('aria-hidden', 'true');
            track.append(node);
        }
        if (settings.future || settings.now !== null) {
            const future = document.createElement('span');
            future.dataset.scheduleDecoration = 'future';
            future.className = 'schedule-future';
            const minute = settings.future ? range.start : settings.now;
            positionInterval(future, { start: minute, end: range.end }, range);
            track.append(future);
            if (!settings.future && minute >= range.start && minute <= range.end) {
                const line = document.createElement('span');
                line.dataset.scheduleDecoration = 'now';
                line.className = 'schedule-now';
                line.style.top = `${(minute - range.start) / (range.end - range.start) * 100}%`;
                line.setAttribute('aria-hidden', 'true');
                track.append(line);
            }
        }
    }

    async function invoke(method, ...args) {
        if (unavailable()) return;
        pending = true;
        try { await dotnet.invokeMethodAsync(method, ...args); }
        finally { pending = false; decorate(); }
    }

    function closeMenu() { menu?.remove(); menu = null; }
    function finish() {
        cancelAnimationFrame(frame);
        frame = 0;
        const previous = gesture;
        gesture = null;
        previous?.preview?.remove();
        previous?.neighborPreview?.remove();
        previous?.label?.remove();
        if (previous?.track.hasPointerCapture?.(previous.pointerId)) previous.track.releasePointerCapture(previous.pointerId);
        return previous;
    }
    function cancel() {
        if (gesture) { suppressUntil = Date.now() + 500; finish(); decorate(); }
    }

    function down(event) {
        if (event.button !== 0 || event.isPrimary === false || unavailable()) return;
        const track = event.target.closest('[data-scheduler-lane]');
        if (!track || !root.contains(track)) return;
        if (event.target.closest('a,input,select,textarea,[contenteditable=true]')) return;
        const card = event.target.closest('[data-scheduler-event]');
        const record = recordFor(card);
        // Do not delegate into the scheduler's generic event editor or active-event gestures.
        event.stopImmediatePropagation();
        closeMenu();
        if (record && !record.draggable) return;
        const range = visibleRange();
        const action = card ? event.target.closest('[data-adjust]')?.dataset.adjust ?? 'move' : 'create';
        const lastEnd = Math.min(1435, range.end);
        gesture = { track, card, record: record ? { ...record } : null, action, pointerId: event.pointerId,
            y: event.clientY, initialY: event.clientY, initialMinute: yMinute(event.clientY, track),
            startMinute: Math.min(lastEnd - step, Math.floor(yMinute(event.clientY, track) / step) * step),
            lastEnd, range, settings: instance.settings, moved: false };
        track.setPointerCapture(event.pointerId);
    }

    function previewNode(track, className) {
        const node = document.createElement('span');
        node.className = className;
        node.setAttribute('aria-hidden', 'true');
        track.append(node);
        return node;
    }
    function paint() {
        const g = gesture;
        if (!g?.moved) return;
        const minute = yMinute(g.y, g.track);
        const change = g.action === 'create'
            ? { start: Math.min(g.startMinute, Math.floor(minute / step) * step), end: Math.min(g.lastEnd, Math.max(g.startMinute + step, Math.ceil(minute / step) * step)) }
            : calculateGesture(g.action, g.record, minute - g.initialMinute, g.range);
        g.change = change;
        g.neighborPreview?.remove();
        g.neighborPreview = null;
        if (!change) {
            g.preview?.remove(); g.preview = null;
            g.label?.remove(); g.label = null;
            return;
        }
        g.preview ??= previewNode(g.track, 'schedule-drag-preview');
        positionInterval(g.preview, change, g.range);
        g.preview.style.setProperty('--activity-color', g.record?.color ?? 'var(--primary)');
        const neighbor = g.record ? neighborPreview(g.action, g.record, change, g.settings.records) : null;
        if (neighbor && neighbor.end > neighbor.start) {
            g.neighborPreview = previewNode(g.track, 'schedule-drag-preview schedule-neighbor-preview');
            positionInterval(g.neighborPreview, neighbor, g.range);
            g.neighborPreview.style.setProperty('--activity-color', neighbor.color);
        }
        if (!g.label) {
            g.label = document.createElement('span');
            g.label.className = `schedule-drag-tooltip ${root.closest('.theme-dark') ? 'theme-dark dark' : 'theme-light'}`;
            document.body.append(g.label);
        }
        g.label.textContent = `${format(change.start)}–${format(change.end)} · ${Math.round(change.end - change.start)} min` + (neighbor ? `\n${format(neighbor.start)}–${format(neighbor.end)}` : '');
        const rect = g.track.getBoundingClientRect();
        g.label.style.left = `${Math.max(8, Math.min(rect.left + 80, window.innerWidth - 240))}px`;
        g.label.style.top = `${Math.max(8, Math.min(g.y + 18, window.innerHeight - 70))}px`;
    }
    function autoScroll() {
        if (!gesture?.moved) return;
        const scroll = viewport();
        if (scroll) {
            const rect = scroll.getBoundingClientRect();
            if (gesture.y < rect.top + 28) scroll.scrollTop -= 8;
            else if (gesture.y > rect.bottom - 28) scroll.scrollTop += 8;
        }
        paint();
        frame = requestAnimationFrame(autoScroll);
    }
    function move(event) {
        const track = lane();
        if (!gesture) {
            if (track && track.contains(event.target)) {
                const minute = yMinute(event.clientY, track);
                const gap = instance.settings?.gaps.find(g => g.start <= minute && minute < g.end);
                const slot = event.target.closest('[data-scheduler-slot]');
                if (slot) slot.title = gap?.title ?? '';
            }
            return;
        }
        if (event.pointerId !== gesture.pointerId) return;
        gesture.y = event.clientY;
        if (!gesture.moved && Math.abs(event.clientY - gesture.initialY) < 5) return;
        event.preventDefault();
        if (!gesture.moved) { gesture.moved = true; frame = requestAnimationFrame(autoScroll); }
        paint();
    }
    async function up(event) {
        if (!gesture || event.pointerId !== gesture.pointerId) return;
        gesture.y = event.clientY;
        paint();
        const g = finish();
        if (!g) return;
        if (g.action === 'create') {
            suppressUntil = Date.now() + 500;
            event.stopImmediatePropagation();
            const change = g.change ?? { start: g.startMinute, end: g.startMinute + step };
            if (change.end > change.start) await invoke('CreateRangeAsync', change.start, change.end);
        } else if (g.moved) {
            suppressUntil = Date.now() + 500;
            event.stopImmediatePropagation();
            if (g.change) await invoke('CommitGestureAsync', g.record.id, g.change.start, g.change.end, g.settings.signature);
        } else if (g.record) {
            // Pointer capture retargets the synthetic click to the lane. Open explicitly on
            // pointer-up, and suppress that click so a stationary gesture edits exactly once.
            suppressUntil = Date.now() + 500;
            event.stopImmediatePropagation();
            await invoke('OpenRecordAsync', g.record.id, false);
        }
    }
    function click(event) {
        if (Date.now() < suppressUntil) { event.preventDefault(); event.stopImmediatePropagation(); return; }
        const card = event.target.closest('[data-scheduler-event]');
        if (card && root.contains(card)) {
            event.preventDefault(); event.stopImmediatePropagation();
            invoke('OpenRecordAsync', card.dataset.schedulerEvent, false);
        }
    }
    function doubleClick(event) {
        if (event.target.closest('[data-scheduler-lane]')) { event.preventDefault(); event.stopImmediatePropagation(); }
    }
    function key(event) {
        if (event.key === 'Escape') { cancel(); closeMenu(); return; }
        const card = event.target.closest('[data-scheduler-event]');
        const slot = event.target.closest('[data-scheduler-slot]');
        if (card && ['Enter', ' ', 'Delete'].includes(event.key)) {
            event.preventDefault(); event.stopImmediatePropagation();
            invoke('OpenRecordAsync', card.dataset.schedulerEvent, event.key === 'Delete');
        } else if (slot && ['Enter', ' '].includes(event.key)) {
            event.preventDefault(); event.stopImmediatePropagation();
            const start = slotMinute(slot);
            invoke('CreateRangeAsync', start, Math.min(1435, visibleRange().end, start + step));
        }
    }
    function context(event) {
        const card = event.target.closest('[data-scheduler-event]');
        if (!card) return;
        event.preventDefault(); event.stopImmediatePropagation(); closeMenu();
        menu = document.createElement('div');
        menu.className = `schedule-context-menu ${root.closest('.theme-dark') ? 'theme-dark dark' : 'theme-light'}`;
        menu.setAttribute('role', 'menu');
        menu.style.left = `${Math.max(8, Math.min(event.clientX, window.innerWidth - 170))}px`;
        menu.style.top = `${Math.max(8, Math.min(event.clientY, window.innerHeight - 100))}px`;
        for (const [label, remove] of [[instance.settings.edit, false], [instance.settings.delete, true]]) {
            const button = document.createElement('button');
            button.type = 'button'; button.textContent = label; button.setAttribute('role', 'menuitem');
            button.addEventListener('click', () => { closeMenu(); invoke('OpenRecordAsync', card.dataset.schedulerEvent, remove); });
            menu.append(button);
        }
        document.body.append(menu); menu.firstElementChild.focus();
    }
    const outside = event => { if (menu && !menu.contains(event.target)) closeMenu(); };
    const pointerCancel = () => cancel();
    const observer = new MutationObserver(mutations => {
        if (mutations.some(m => [...m.addedNodes].some(n => n.nodeType === 1 && (n.matches('[data-scheduler-event],[data-scheduler-lane]') || n.querySelector('[data-scheduler-lane]'))))) decorate();
    });
    observer.observe(root, { childList: true, subtree: true });
    root.addEventListener('pointerdown', down, true);
    root.addEventListener('pointermove', move, true);
    root.addEventListener('pointerup', up, true);
    root.addEventListener('pointercancel', pointerCancel, true);
    root.addEventListener('click', click, true);
    root.addEventListener('dblclick', doubleClick, true);
    root.addEventListener('keydown', key, true);
    root.addEventListener('contextmenu', context, true);
    document.addEventListener('pointerdown', outside, true);
    window.addEventListener('blur', pointerCancel);
    function dispose() {
        cancel(); closeMenu(); observer.disconnect();
        root.removeEventListener('pointerdown', down, true);
        root.removeEventListener('pointermove', move, true);
        root.removeEventListener('pointerup', up, true);
        root.removeEventListener('pointercancel', pointerCancel, true);
        root.removeEventListener('click', click, true);
        root.removeEventListener('dblclick', doubleClick, true);
        root.removeEventListener('keydown', key, true);
        root.removeEventListener('contextmenu', context, true);
        document.removeEventListener('pointerdown', outside, true);
        window.removeEventListener('blur', pointerCancel);
    }
    return instance;
}

export function dispose(root) { instances.get(root)?.dispose(); instances.delete(root); }
