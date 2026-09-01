(function () {
    'use strict';

    const contenedor = document.getElementById('chat-asistente');
    const toggle = document.getElementById('chat-asistente-toggle');
    const panel = document.getElementById('chat-asistente-panel');
    const mensajesEl = document.getElementById('chat-asistente-mensajes');
    const form = document.getElementById('chat-asistente-form');
    const input = document.getElementById('chat-asistente-input');

    if (!contenedor) return;

    let historial = [];
    let enviando = false;

    function tokenCsrf() {
        const meta = document.querySelector('meta[name="csrf-token"]');
        return meta ? meta.getAttribute('content') : '';
    }

    function alternarPanel(abrir) {
        const seAbre = abrir ?? panel.hasAttribute('hidden');
        panel.hidden = !seAbre;
        contenedor.classList.toggle('abierto', seAbre);
        toggle.setAttribute('aria-expanded', String(seAbre));
        if (seAbre) input.focus();
    }

    toggle.addEventListener('click', () => alternarPanel());

    function agregarMensaje(texto, rol) {
        const burbuja = document.createElement('div');
        burbuja.className = 'chat-asistente-msg ' + (rol === 'user' ? 'chat-asistente-msg-user' : rol === 'error' ? 'chat-asistente-msg-error' : 'chat-asistente-msg-bot');
        burbuja.textContent = texto;
        mensajesEl.appendChild(burbuja);
        mensajesEl.scrollTop = mensajesEl.scrollHeight;
        return burbuja;
    }

    function mostrarEscribiendo() {
        const indicador = document.createElement('div');
        indicador.className = 'chat-asistente-typing';
        indicador.id = 'chat-asistente-escribiendo';
        indicador.innerHTML = '<span></span><span></span><span></span>';
        mensajesEl.appendChild(indicador);
        mensajesEl.scrollTop = mensajesEl.scrollHeight;
    }

    function ocultarEscribiendo() {
        const indicador = document.getElementById('chat-asistente-escribiendo');
        if (indicador) indicador.remove();
    }

    form.addEventListener('submit', async (e) => {
        e.preventDefault();
        const mensaje = input.value.trim();
        if (!mensaje || enviando) return;

        agregarMensaje(mensaje, 'user');
        input.value = '';
        enviando = true;
        mostrarEscribiendo();

        try {
            const resp = await fetch('/api/chat/mensaje', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    'X-CSRF-TOKEN': tokenCsrf(),
                },
                body: JSON.stringify({ mensaje, historial }),
            });

            ocultarEscribiendo();

            if (!resp.ok) {
                agregarMensaje('No pude responder justo ahora. Probá de nuevo en un momento.', 'error');
                return;
            }

            const data = await resp.json();
            agregarMensaje(data.respuesta, 'bot');

            historial.push({ rol: 'user', texto: mensaje });
            historial.push({ rol: 'assistant', texto: data.respuesta });
            if (historial.length > 20) historial = historial.slice(-20);
        } catch (err) {
            ocultarEscribiendo();
            agregarMensaje('No pude conectarme. Revisá tu conexión e intentá de nuevo.', 'error');
        } finally {
            enviando = false;
        }
    });
})();
