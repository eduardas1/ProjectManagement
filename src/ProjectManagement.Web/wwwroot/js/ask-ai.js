(function () {
    'use strict';
    const dialog = document.getElementById('ask-ai');
    if (!dialog) return;
    const form = dialog.querySelector('[data-ai-form]');
    const chat = dialog.querySelector('[data-ai-chat]');
    const question = form.elements.question;
    const submit = form.querySelector('[type=submit]');
    const stop = form.querySelector('[data-ai-stop]');
    const reset = form.querySelector('[data-ai-reset]');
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

    function details(parent, label) {
        const node = element('details', '', 'ask-ai-details');
        node.append(element('summary', label));
        parent.append(node);
        return node;
    }

    function contextMessage(parent, message, added) {
        const labels = { system: 'System prompt', user: 'User', assistant: 'Model', tool: 'Tool result' };
        const card = block(parent, '', message.role);
        card.append(element('strong', labels[message.role] || 'Message'));
        if (added) card.append(element('span', 'New', 'label label-default ask-ai-new'));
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

    function render(event, run, answer, trace) {
        const data = event.data;
        const step = data.step;
        switch (event.type) {
            case 'request': {
                const request = details(trace, 'Model request ' + step);
                for (const [index, message] of data.messages.entries()) {
                    contextMessage(request, message, index >= data.previousLength);
                }
                if (data.tools.length) {
                    block(details(request, 'Tools'), JSON.stringify(data.tools, null, 2), 'toolCall', 'pre');
                }
                break;
            }
            case 'model':
                contextMessage(details(trace, 'Model response ' + step), data.message, false);
                break;
            case 'toolCall':
                block(details(trace, data.name), data.arguments, 'toolCall', 'pre');
                break;
            case 'toolResult': {
                const result = details(trace, 'Tool result');
                block(result, JSON.stringify(data.output, null, 2), 'tool', 'pre');
                if (data.search) references(result, [data.search]);
                break;
            }
            case 'answer':
                answer.textContent = data.text;
                references(run, data.links);
                return true;
            case 'error':
                answer.textContent = data.text;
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
        const trace = details(run, 'Run details');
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
            await readEvents(response, item => { complete = render(item, run, answer, trace) || complete; });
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
        question.value = '';
        question.focus();
    });
    $('#ask-ai').on('shown.bs.modal', () => question.focus());
})();
