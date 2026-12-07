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

    function contextMessage(parent, message) {
        const labels = { system: 'System prompt', user: 'User', assistant: 'Model', tool: 'Tool result' };
        const card = block(parent, '', message.role);
        card.append(element('strong', labels[message.role] || 'Message'));
        if (message.content) card.append(element('pre', message.content));
        for (const call of message.calls || []) {
            block(card, JSON.stringify(call, null, 2), 'toolCall', 'pre');
        }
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

    function render(event, answer, trace) {
        const data = event.data;
        const step = data.step;
        switch (event.type) {
            case 'request': {
                const request = traceStep(trace, 'Model request ' + step);
                request.append(element('p', data.messages.length + ' context messages', 'text-muted'));
                if (step === 1) {
                    for (const message of data.messages) contextMessage(request, message);
                    if (data.tools.length) {
                        block(traceStep(request, 'Tools'), JSON.stringify(data.tools, null, 2), 'toolCall', 'pre');
                    }
                }
                break;
            }
            case 'model': {
                if (data.message.content || !data.message.calls?.length) {
                    contextMessage(traceStep(trace, 'Model response ' + step),
                        { role: data.message.role, content: data.message.content });
                }
                break;
            }
            case 'toolCall':
                block(traceStep(trace, 'Search call'), data.arguments, 'toolCall', 'pre');
                break;
            case 'toolResult': {
                const result = traceStep(trace, 'Search result');
                block(result, JSON.stringify(data.output, null, 2), 'tool', 'pre');
                if (data.search) references(result, [data.search]);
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
                complete = render(item, answer, trace) || complete;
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
