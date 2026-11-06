(function () {
    'use strict';

    var MAX_INTENTOS_POLLING = 90; // ~3 minutos a 2s por intento

    var googleClientId = '';

    function tokenCsrf() {
        var meta = document.querySelector('meta[name="csrf-token"]');
        return meta ? meta.getAttribute('content') : '';
    }

    function postJson(url, body) {
        return fetch(url, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': tokenCsrf() },
            body: JSON.stringify(body)
        }).then(function (r) { return r.json(); });
    }

    function cargarScript(src) {
        return new Promise(function (resolve, reject) {
            if (document.querySelector('script[src="' + src + '"]')) { resolve(); return; }
            var s = document.createElement('script');
            s.src = src;
            s.async = true;
            s.onload = function () { resolve(); };
            s.onerror = function () { reject(new Error('No se pudo cargar ' + src)); };
            document.head.appendChild(s);
        });
    }

    function setEstado(mensaje, esError) {
        var span = document.getElementById('imagen-importar-estado');
        if (!span) return;
        span.textContent = mensaje || '';
        span.classList.toggle('text-danger', !!esError);
        span.classList.toggle('text-muted', !esError);
    }

    function habilitarBotones(habilitar) {
        ['btn-google-photos', 'btn-google-drive'].forEach(function (id) {
            var btn = document.getElementById(id);
            if (btn && !btn.hasAttribute('data-no-configurado')) btn.disabled = !habilitar;
        });
    }

    function actualizarPreview() {
        var input = document.getElementById('ImagenUrl');
        var preview = document.getElementById('imagen-preview');
        if (!input || !preview) return;
        if (input.value) {
            preview.src = input.value;
            preview.classList.remove('d-none');
        } else {
            preview.classList.add('d-none');
        }
    }

    function aplicarResultadoImagen(resultado) {
        habilitarBotones(true);
        if (!resultado || !resultado.exitoso) {
            setEstado((resultado && resultado.mensajeError) || 'No se pudo importar la imagen.', true);
            return;
        }
        var input = document.getElementById('ImagenUrl');
        input.value = resultado.url;
        actualizarPreview();
        revalidarCampo(input);
        setEstado('Imagen importada correctamente.');
    }

    function revalidarCampo(input) {
        // Asignar .value por JS no dispara los eventos que escucha jQuery Validate, así que un
        // mensaje de error viejo (de algo que se haya escrito antes a mano) se queda pegado en
        // pantalla aunque el valor nuevo sí sea válido. Esto fuerza a que se vuelva a evaluar.
        if (window.jQuery && jQuery.fn && jQuery.fn.valid) {
            jQuery(input).valid();
        } else {
            input.dispatchEvent(new Event('input', { bubbles: true }));
            input.dispatchEvent(new Event('blur', { bubbles: true }));
        }
    }

    function manejarError(e) {
        habilitarBotones(true);
        if (window.console && console.error) console.error('Selector de imagen:', e);

        var detalle = 'no se pudo completar la operación.';
        if (e) {
            if (e.message) detalle = e.message;
            else if (e.error && e.error.message) detalle = e.error.message;
            else if (typeof e.error === 'string') detalle = e.error;
            else if (typeof e === 'string') detalle = e;
        }
        setEstado('Error: ' + detalle + ' (revisa la consola del navegador, F12, para más detalle)', true);
    }

    // --- Google (Drive y Fotos comparten autenticación vía Google Identity Services) ---

    function obtenerTokenGoogle(scope) {
        return cargarScript('https://accounts.google.com/gsi/client').then(function () {
            return new Promise(function (resolve, reject) {
                var client = google.accounts.oauth2.initTokenClient({
                    client_id: googleClientId,
                    scope: scope,
                    callback: function (resp) {
                        if (resp.error) { reject(new Error(resp.error)); return; }
                        resolve(resp.access_token);
                    }
                });
                client.requestAccessToken();
            });
        });
    }

    function abrirGoogleDrive() {
        habilitarBotones(false);
        setEstado('Abriendo Google Drive...');
        obtenerTokenGoogle('https://www.googleapis.com/auth/drive.readonly')
            .then(function (token) {
                return cargarScript('https://apis.google.com/js/api.js')
                    .then(function () { return new Promise(function (resolve) { gapi.load('picker', resolve); }); })
                    .then(function () {
                        var picker = new google.picker.PickerBuilder()
                            .addView(google.picker.ViewId.DOCS_IMAGES)
                            .setOAuthToken(token)
                            .setCallback(function (data) {
                                if (data.action === google.picker.Action.PICKED) {
                                    setEstado('Descargando desde Google Drive...');
                                    postJson('/Admin/Productos/ImagenGoogleDrive', { fileId: data.docs[0].id, accessToken: token })
                                        .then(aplicarResultadoImagen)
                                        .catch(manejarError);
                                } else if (data.action === google.picker.Action.CANCEL) {
                                    habilitarBotones(true);
                                    setEstado('');
                                }
                            })
                            .build();
                        picker.setVisible(true);
                    });
            })
            .catch(manejarError);
    }

    function abrirGooglePhotos() {
        habilitarBotones(false);
        setEstado('Abriendo Google Fotos...');

        // Google Identity Services abre SU PROPIO popup para el login/consentimiento — si nosotros
        // abrimos otro popup antes (o al mismo tiempo), el navegador solo deja pasar uno de los dos
        // por clic y el segundo queda bloqueado en silencio. Por eso el nuestro se abre recién
        // cuando el de Google ya se cerró y tenemos el token — es la primera acción del callback,
        // así que sigue contando como iniciada por el usuario.
        obtenerTokenGoogle('https://www.googleapis.com/auth/photospicker.mediaitems.readonly')
            .then(function (token) {
                // Chrome suele bloquear esta ventana porque ya no cuenta como parte del clic original
                // (el login de Google se interpuso). Si pasa, no fallamos: se muestra un botón y el
                // segundo clic del usuario abre la ventana, que así nunca se bloquea.
                var popup = window.open('about:blank', '_blank', 'width=520,height=680');

                postJson('/Admin/Productos/ImagenGooglePhotos/Sesion', { accessToken: token })
                    .then(function (sesion) {
                        if (!sesion.exitoso) {
                            if (popup) popup.close();
                            setEstado(sesion.mensajeError || 'No se pudo abrir Google Fotos.', true);
                            habilitarBotones(true);
                            return;
                        }
                        if (popup) {
                            popup.location.href = urlPickerConAutoclose(sesion.pickerUri);
                            setEstado('Elige una foto en la ventana de Google Fotos...');
                            esperarSeleccionGooglePhotos(sesion.sessionId, token, 0, popup);
                        } else {
                            mostrarBotonAbrirGooglePhotos(sesion, token);
                        }
                    })
                    .catch(function (e) { if (popup) popup.close(); manejarError(e); });
            })
            .catch(manejarError);
    }

    // La página de Google usa Cross-Origin-Opener-Policy: el navegador corta el vínculo con la
    // ventana y popup.close() deja de funcionar. Con /autoclose es Google quien la cierra al
    // terminar la selección (documentado en la guía del Picker API).
    function urlPickerConAutoclose(pickerUri) {
        return pickerUri.replace(/\/+$/, '') + '/autoclose';
    }

    function mostrarBotonAbrirGooglePhotos(sesion, token) {
        var span = document.getElementById('imagen-importar-estado');
        if (!span) return;
        span.classList.remove('text-danger');
        span.classList.add('text-muted');
        span.textContent = 'Listo: ';
        var btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'btn btn-primary btn-sm ms-1';
        btn.textContent = 'Abrir Google Fotos';
        btn.addEventListener('click', function () {
            var popup = window.open(urlPickerConAutoclose(sesion.pickerUri), '_blank', 'width=520,height=680');
            setEstado('Elige una foto en la ventana de Google Fotos...');
            esperarSeleccionGooglePhotos(sesion.sessionId, token, 0, popup);
        });
        span.appendChild(btn);
    }

    function esperarSeleccionGooglePhotos(sessionId, token, intento, popup) {
        if (intento >= MAX_INTENTOS_POLLING) {
            habilitarBotones(true);
            setEstado('Se agotó el tiempo de espera para elegir la foto.', true);
            if (popup && !popup.closed) popup.close();
            return;
        }

        postJson('/Admin/Productos/ImagenGooglePhotos/Estado', { sessionId: sessionId, accessToken: token })
            .then(function (estado) {
                if (estado.listo) {
                    if (popup && !popup.closed) popup.close();
                    setEstado('Descargando foto elegida...');
                    postJson('/Admin/Productos/ImagenGooglePhotos/Confirmar', { sessionId: sessionId, accessToken: token })
                        .then(aplicarResultadoImagen)
                        .catch(manejarError);
                } else {
                    setTimeout(function () { esperarSeleccionGooglePhotos(sessionId, token, intento + 1, popup); }, 2000);
                }
            })
            .catch(manejarError);
    }

    document.addEventListener('DOMContentLoaded', function () {
        var contenedor = document.getElementById('imagen-importar-botones');
        if (!contenedor) return;

        googleClientId = contenedor.getAttribute('data-google-client-id') || '';

        var inputUrl = document.getElementById('ImagenUrl');
        if (inputUrl) inputUrl.addEventListener('input', actualizarPreview);

        // Subir una foto desde el equipo: se guarda en la base y el campo queda con su URL.
        var btnArchivo = document.getElementById('btn-subir-archivo');
        var inputArchivo = document.getElementById('input-subir-archivo');
        if (btnArchivo && inputArchivo) {
            btnArchivo.addEventListener('click', function () { inputArchivo.click(); });
            inputArchivo.addEventListener('change', function () {
                var archivo = inputArchivo.files && inputArchivo.files[0];
                if (!archivo) return;
                if (archivo.size > 8 * 1024 * 1024) {
                    setEstado('La imagen supera el tamaño máximo permitido (8 MB).', true);
                    inputArchivo.value = '';
                    return;
                }
                var datos = new FormData();
                datos.append('archivo', archivo);
                btnArchivo.disabled = true;
                setEstado('Subiendo imagen...');
                fetch('/Admin/Productos/ImagenArchivo', {
                    method: 'POST',
                    headers: { 'X-CSRF-TOKEN': tokenCsrf() },
                    body: datos
                })
                    .then(function (r) {
                        if (!r.ok) throw new Error('el servidor respondió ' + r.status);
                        return r.json();
                    })
                    .then(aplicarResultadoImagen)
                    .catch(manejarError)
                    .finally(function () {
                        btnArchivo.disabled = false;
                        inputArchivo.value = '';
                    });
            });
        }

        var btnPhotos = document.getElementById('btn-google-photos');
        var btnDrive = document.getElementById('btn-google-drive');

        if (btnPhotos && !btnPhotos.disabled) btnPhotos.addEventListener('click', abrirGooglePhotos);
        else if (btnPhotos) btnPhotos.setAttribute('data-no-configurado', 'true');

        if (btnDrive && !btnDrive.disabled) btnDrive.addEventListener('click', abrirGoogleDrive);
        else if (btnDrive) btnDrive.setAttribute('data-no-configurado', 'true');
    });
})();
