(function () {
    'use strict';

    var CARRITO_KEY = 'ecommerce_carrito';

    var contenedor = document.getElementById('carrito-contenido');
    var badge = document.getElementById('carrito-contador');
    var body = document.body;

    function autenticado() {
        return body.getAttribute('data-authenticated') === 'true';
    }

    function tokenCsrf() {
        var meta = document.querySelector('meta[name="csrf-token"]');
        return meta ? meta.getAttribute('content') : '';
    }

    // --- localStorage: carrito de invitado ---

    function leerCarritoLocal() {
        try {
            var raw = localStorage.getItem(CARRITO_KEY);
            return raw ? JSON.parse(raw) : [];
        } catch (e) {
            return [];
        }
    }

    function guardarCarritoLocal(items) {
        localStorage.setItem(CARRITO_KEY, JSON.stringify(items));
    }

    function agregarItemLocal(productoId, cantidad) {
        var items = leerCarritoLocal();
        var existente = items.find(function (i) { return i.productoId === productoId; });
        if (existente) existente.cantidad += cantidad;
        else items.push({ productoId: productoId, cantidad: cantidad });
        guardarCarritoLocal(items);
    }

    function actualizarItemLocal(productoId, cantidad) {
        var items = leerCarritoLocal();
        if (cantidad <= 0) {
            items = items.filter(function (i) { return i.productoId !== productoId; });
        } else {
            var existente = items.find(function (i) { return i.productoId === productoId; });
            if (existente) existente.cantidad = cantidad;
        }
        guardarCarritoLocal(items);
    }

    function eliminarItemLocal(productoId) {
        var items = leerCarritoLocal().filter(function (i) { return i.productoId !== productoId; });
        guardarCarritoLocal(items);
    }

    function contarItemsLocal() {
        return leerCarritoLocal().reduce(function (acc, i) { return acc + i.cantidad; }, 0);
    }

    function itemsLocalParaServidor() {
        return leerCarritoLocal().map(function (i) { return { productoId: i.productoId, cantidad: i.cantidad }; });
    }

    // --- UI: badge y toast ---

    function actualizarBadge(cantidad) {
        // El navbar tiene un contador en desktop (#carrito-contador) y otro junto al botón de menú en móvil.
        var badges = Array.prototype.slice.call(document.querySelectorAll('.carrito-contador-espejo'));
        if (badge) badges.push(badge);
        badges.forEach(function (b) {
            b.textContent = cantidad > 99 ? '99+' : cantidad;
            b.style.display = cantidad > 0 ? 'inline-block' : 'none';
        });
    }

    function mostrarToast(mensaje) {
        var toastEl = document.getElementById('toast-carrito');
        if (!toastEl || typeof bootstrap === 'undefined') return;
        document.getElementById('toast-carrito-mensaje').textContent = mensaje;
        bootstrap.Toast.getOrCreateInstance(toastEl).show();
    }

    // --- Llamadas al servidor (siempre devuelven el HTML del partial _CarritoContenido) ---

    function postCarrito(url, bodyObj) {
        return fetch(url, {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json',
                'X-CSRF-TOKEN': tokenCsrf()
            },
            body: JSON.stringify(bodyObj === undefined ? null : bodyObj)
        }).then(function (r) {
            if (!r.ok) throw new Error('Error en la operación del carrito');
            return r.text();
        });
    }

    function refrescarContenido() {
        if (!contenedor) return Promise.resolve();
        var body = autenticado() ? null : itemsLocalParaServidor();
        return postCarrito('/Carrito/Contenido', body).then(function (html) {
            contenedor.innerHTML = html;
        });
    }

    function refrescarContador() {
        if (autenticado()) {
            return fetch('/Carrito/Contador')
                .then(function (r) { return r.json(); })
                .then(function (data) { actualizarBadge(data.cantidad); });
        }
        actualizarBadge(contarItemsLocal());
        return Promise.resolve();
    }

    // --- Sincronización al cargar página (invitado -> autenticado) ---

    function inicializarCarrito() {
        if (autenticado()) {
            var local = leerCarritoLocal();
            if (local.length > 0) {
                postCarrito('/Carrito/Sincronizar', local).then(function (html) {
                    localStorage.removeItem(CARRITO_KEY);
                    if (contenedor) contenedor.innerHTML = html;
                    return refrescarContador();
                });
                return;
            }
            if (contenedor) refrescarContenido();
            refrescarContador();
        } else {
            actualizarBadge(contarItemsLocal());
            if (contenedor) refrescarContenido();
        }
    }

    // --- Agregar al carrito (usado por el grid del catálogo y la página de detalle) ---

    window.agregarAlCarrito = function (productoId, cantidad) {
        cantidad = cantidad || 1;

        if (autenticado()) {
            postCarrito('/Carrito/Agregar', { productoId: productoId, cantidad: cantidad }).then(function (html) {
                if (contenedor) contenedor.innerHTML = html;
                mostrarToast('Agregado al carrito.');
                refrescarContador();
            });
        } else {
            agregarItemLocal(productoId, cantidad);
            actualizarBadge(contarItemsLocal());
            mostrarToast('Agregado al carrito.');
            if (contenedor) refrescarContenido();
        }
    };

    function inicializarBotonesAgregar() {
        document.body.addEventListener('click', function (e) {
            var boton = e.target.closest('.btn-agregar-carrito');
            if (!boton) return;

            var productoId = parseInt(boton.getAttribute('data-producto-id'), 10);
            var cantidad = 1;

            var inputSelector = boton.getAttribute('data-cantidad-input');
            if (inputSelector) {
                var input = document.querySelector(inputSelector);
                if (input) cantidad = parseInt(input.value, 10) || 1;
            } else if (boton.getAttribute('data-cantidad')) {
                cantidad = parseInt(boton.getAttribute('data-cantidad'), 10) || 1;
            }

            window.agregarAlCarrito(productoId, cantidad);

            // Feedback visual inmediato en el propio botón (además del toast)
            boton.classList.remove('is-added');
            void boton.offsetWidth; // reinicia la animación si se pulsa varias veces seguidas
            boton.classList.add('is-added');
            setTimeout(function () { boton.classList.remove('is-added'); }, 700);
        });

        // +/- de la página de detalle de producto
        document.body.addEventListener('click', function (e) {
            var restar = e.target.closest('.btn-detalle-restar');
            var sumar = e.target.closest('.btn-detalle-sumar');
            if (!restar && !sumar) return;

            var input = document.getElementById('detalle-cantidad');
            if (!input) return;

            var valor = parseInt(input.value, 10) || 1;
            var max = parseInt(input.getAttribute('max'), 10) || valor;
            valor = restar ? Math.max(1, valor - 1) : Math.min(max, valor + 1);
            input.value = valor;
        });
    }

    // --- Página /Carrito: cambiar cantidad, eliminar ---

    function actualizarCantidad(productoId, cantidad) {
        if (autenticado()) {
            postCarrito('/Carrito/ActualizarCantidad', { productoId: productoId, cantidad: cantidad }).then(function (html) {
                contenedor.innerHTML = html;
                refrescarContador();
            });
        } else {
            actualizarItemLocal(productoId, cantidad);
            refrescarContenido().then(function () { actualizarBadge(contarItemsLocal()); });
        }
    }

    function eliminarDelCarrito(productoId) {
        if (autenticado()) {
            postCarrito('/Carrito/Eliminar', { productoId: productoId }).then(function (html) {
                contenedor.innerHTML = html;
                refrescarContador();
            });
        } else {
            eliminarItemLocal(productoId);
            refrescarContenido().then(function () { actualizarBadge(contarItemsLocal()); });
        }
    }

    function inicializarPaginaCarrito() {
        if (!contenedor) return;

        contenedor.addEventListener('click', function (e) {
            var fila = e.target.closest('tr[data-producto-id]');
            if (!fila) return;
            var productoId = parseInt(fila.getAttribute('data-producto-id'), 10);
            var input = fila.querySelector('.input-carrito-cantidad');

            if (e.target.closest('.btn-carrito-eliminar')) {
                eliminarDelCarrito(productoId);
                return;
            }

            if (e.target.closest('.btn-carrito-restar') && input) {
                var nuevoValor = Math.max(1, (parseInt(input.value, 10) || 1) - 1);
                input.value = nuevoValor;
                actualizarCantidad(productoId, nuevoValor);
                return;
            }

            if (e.target.closest('.btn-carrito-sumar') && input) {
                var max = parseInt(input.getAttribute('max'), 10) || 999;
                var nuevoValorSuma = Math.min(max, (parseInt(input.value, 10) || 1) + 1);
                input.value = nuevoValorSuma;
                actualizarCantidad(productoId, nuevoValorSuma);
            }
        });

        contenedor.addEventListener('change', function (e) {
            var input = e.target.closest('.input-carrito-cantidad');
            if (!input) return;
            var productoId = parseInt(input.getAttribute('data-producto-id'), 10);
            var cantidad = Math.max(1, parseInt(input.value, 10) || 1);
            actualizarCantidad(productoId, cantidad);
        });
    }

    document.addEventListener('DOMContentLoaded', function () {
        inicializarBotonesAgregar();
        inicializarPaginaCarrito();
        inicializarCarrito();
    });
})();
