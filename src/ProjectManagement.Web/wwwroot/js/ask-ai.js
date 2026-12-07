(function () {
    'use strict';
    const dialog = document.getElementById('ask-ai');
    if (!dialog) return;
    const form = dialog.querySelector('[data-ai-form]');
    const chat = dialog.querySelector('[data-ai-chat]');
    const tracePanel = dialog.querySelector('#ask-ai-trace');
    const traces = tracePanel.querySelector('[data-ai-traces]');
    const question = form.elements.question;
    const submit = form.querySelector('[type=submit]');
    const stop = form.querySelector('[data-ai-stop]');
    const reset = dialog.querySelector('[data-ai-reset]');
    let conversation = crypto.randomUUID();
    let active;

    function element(tag, text, className) {
        const node = document.createElement(tag);
        if (className) node.className = className;
        if (text) node.textContent = text;
        return node;
    }

    function block(parent, text, role, tag) {
        const node = element(tag || 'div', text, 'ask-ai-block');
        node.dataset.role = role;
        node.dir = 'auto';
        parent.append(node);
        return node;
    }

    function traceStep(parent, label) {
        const node = element('section', '', 'ask-ai-step');
        node.append(element('h6', label));
        parent.append(node);
        return node;
    }

    function references(parent, links) {
        if (!links || !links.length) return;
        const list = element('ul', '', 'list-unstyled ask-ai-references');
        for (const reference of links) {
            const url = new URL(reference.url, location.origin);
            if (url.origin !== location.origin) continue;
            const link = element('a', reference.label);
            link.href = url.href;
            link.target = '_blank';
            link.rel = 'noopener';
            const item = element('li');
            item.append(link);
            list.append(item);
        }
        parent.append(list);
    }

    function renderAnswer(answer, data) {
        const searchLinks = [];
        const citations = new Map();
        for (const reference of data.links || []) {
            if (reference.isSearch) {
                searchLinks.push(reference);
            } else if (reference.citation) {
                const url = new URL(reference.url, location.origin);
                if (url.origin !== location.origin) continue;
                const old = citations.get(reference.citation);
                citations.set(reference.citation, old === undefined || old === url.href ? url.href : null);
            }
        }
        const names = [...citations.keys()].filter(name => citations.get(name)).sort((a, b) => b.length - a.length);
        answer.replaceChildren();
        let last = 0;
        if (names.length) {
            const options = names.map(name => name.replace(/[|\\{}()[\]^$+*?.]/g, '\\$&')).join('|');
            const mention = new RegExp('(?<![\\p{L}\\p{N}_-])(?:' + options + ')(?![\\p{L}\\p{N}_-])', 'gu');
            for (const match of data.text.matchAll(mention)) {
                answer.append(data.text.slice(last, match.index));
                const link = element('a', match[0]);
                link.href = citations.get(match[0]);
                link.target = '_blank';
                link.rel = 'noopener';
                answer.append(link);
                last = match.index + match[0].length;
            }
        }
        answer.append(data.text.slice(last));
        references(answer.parentElement, searchLinks);
    }

    function selectTrace(trace) {
        for (const other of traces.children) other.hidden = other !== trace;
        traces.scrollTop = 0;
    }

    async function readEvents(response, onEvent) {
        const reader = response.body.getReader();
        const decoder = new TextDecoder();
        let pending = '';
        while (true) {
            const chunk = await reader.read();
            pending += decoder.decode(chunk.value, { stream: !chunk.done });
            const lines = pending.split('\n');
            pending = lines.pop();
            for (const line of lines) if (line) onEvent(JSON.parse(line));
            if (chunk.done) break;
        }
        if (pending.trim()) onEvent(JSON.parse(pending));
    }

    function render(event, answer, trace, technical) {
        const data = event.data;
        const step = data.step;
        switch (event.type) {
            case 'request': {
                const request = traceStep(trace, 'Model request ' + step);
                const added = data.messages.length - data.previousLength;
                const label = step === 1 ? 'System prompt, project and question' : '+' + added + ' context messages';
                block(request, label, 'system');
                const snapshot = traceStep(technical, 'Model request ' + step);
                block(snapshot, JSON.stringify(data.messages, null, 2), 'system', 'pre');
                break;
            }
            case 'model': {
                const calls = data.message.calls?.length || 0;
                const label = calls ? calls + (calls === 1 ? ' search requested' : ' searches requested') : 'Answer returned';
                block(traceStep(trace, 'Model response ' + step), label, 'assistant');
                break;
            }
            case 'toolCall': {
                const call = traceStep(trace, 'Search call');
                let query;
                try { query = JSON.parse(data.arguments); } catch { }
                if (!query || !query.scope) {
                    block(call, 'Invalid search arguments', 'toolCall');
                    break;
                }
                const condition = query.expression || 'All records';
                const suffix = query.page > 1 ? ' · Page ' + query.page : '';
                block(call, query.scope + suffix + '\n' + condition, 'toolCall');
                break;
            }
            case 'toolResult': {
                const result = traceStep(trace, 'Search result');
                const output = data.output;
                const summary = output.error || output.total + (output.total === 1 ? ' match' : ' matches');
                const card = block(result, summary, 'tool');
                const sample = (output.rows || []).slice(0, 3).map(row => [row.key, row.title].filter(Boolean).join(' · '));
                if (sample.length) card.append(document.createTextNode('\n' + sample.join('\n')));
                if (data.search) references(result, [data.search]);
                const payload = traceStep(technical, 'Search result');
                block(payload, JSON.stringify(output, null, 2), 'tool', 'pre');
                break;
            }
            case 'answer':
                renderAnswer(answer, data);
                return true;
            case 'error':
                answer.textContent = data.text;
                block(traceStep(trace, 'Request ended'), data.text, 'assistant');
                return true;
        }
        return false;
    }

    form.addEventListener('submit', async function (event) {
        event.preventDefault();
        const text = question.value.trim();
        if (!text || active) return;
        const body = new URLSearchParams(new FormData(form));
        body.set('conversationId', conversation);
        body.set('question', text);
        question.value = '';
        const run = element('article', '', 'ask-ai-run');
        chat.append(run);
        block(run, text, 'user');
        const answer = block(run, 'Working…', 'assistant');
        const trace = element('div', '', 'ask-ai-run-trace');
        const technical = document.createElement('details');
        technical.className = 'ask-ai-technical';
        technical.append(element('summary', 'Technical details'));
        const steps = element('div');
        trace.append(steps, technical);
        traces.append(trace);
        selectTrace(trace);
        const traceButton = element('button', 'Run details', 'btn btn-default btn-xs ask-ai-trace-button');
        traceButton.type = 'button';
        traceButton.setAttribute('aria-controls', tracePanel.id);
        traceButton.addEventListener('click', () => {
            selectTrace(trace);
            tracePanel.scrollIntoView({ block: 'nearest' });
        });
        run.append(traceButton);
        chat.scrollTop = chat.scrollHeight;
        active = new AbortController();
        submit.disabled = true;
        reset.disabled = true;
        stop.hidden = false;
        try {
            const response = await fetch(form.action, {
                method: 'POST', headers: { 'X-Requested-With': 'XMLHttpRequest' },
                body, signal: active.signal, cache: 'no-store'
            });
            if (!response.ok || !response.headers.get('Content-Type')?.startsWith('application/x-ndjson')) {
                if (response.status === 401) throw new Error('Sign in again.');
                if (response.status === 429) throw new Error('Wait a moment and try again.');
                throw new Error('Could not start the request.');
            }
            let complete = false;
            await readEvents(response, item => {
                const follow = traces.scrollTop + traces.clientHeight >= traces.scrollHeight - 24;
                complete = render(item, answer, steps, technical) || complete;
                if (follow && !trace.hidden) traces.scrollTop = traces.scrollHeight;
            });
            if (!complete) answer.textContent = 'The connection ended. Try again.';
        } catch (error) {
            answer.textContent = error.name === 'AbortError' ? 'Stopped.' : error.message;
        } finally {
            active = null;
            submit.disabled = false;
            reset.disabled = false;
            stop.hidden = true;
        }
    });

    stop.addEventListener('click', () => active?.abort());
    reset.addEventListener('click', function () {
        if (active) return;
        conversation = crypto.randomUUID();
        chat.replaceChildren();
        traces.replaceChildren();
        question.value = '';
        question.focus();
    });
    $('#ask-ai').on('shown.bs.modal', () => question.focus());
})();
