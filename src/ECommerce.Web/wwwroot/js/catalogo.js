(function () {
    'use strict';

    var grid = document.getElementById('catalogo-grid');
    var form = document.getElementById('filtro-form');
    if (!grid || !form) return;

    var busqueda = document.getElementById('filtro-busqueda');
    var categoria = document.getElementById('filtro-categoria');
    var marca = document.getElementById('filtro-marca');
    var precioMin = document.getElementById('filtro-precio-min');
    var precioMax = document.getElementById('filtro-precio-max');

    function debounce(fn, waitMs) {
        var timeoutId;
        return function () {
            clearTimeout(timeoutId);
            var args = arguments;
            var context = this;
            timeoutId = setTimeout(function () { fn.apply(context, args); }, waitMs);
        };
    }

    function buildQueryStringFromForm() {
        var params = new URLSearchParams();
        if (busqueda.value.trim()) params.set('Busqueda', busqueda.value.trim());
        if (categoria.value) params.set('CategoriaId', categoria.value);
        if (marca.value) params.set('MarcaId', marca.value);
        if (precioMin.value) params.set('PrecioMin', precioMin.value);
        if (precioMax.value) params.set('PrecioMax', precioMax.value);
        params.set('Page', '1');
        return params.toString();
    }

    /** Carga el grid vía /Catalogo/Grid y actualiza la URL visible como si fuera /Catalogo/Index. */
    function cargarGrid(indexUrl) {
        var queryString = indexUrl.split('?')[1] || '';
        var gridUrl = '/Catalogo/Grid' + (queryString ? '?' + queryString : '');

        grid.setAttribute('aria-busy', 'true');

        fetch(gridUrl, { headers: { 'X-Requested-With': 'fetch' } })
            .then(function (response) {
                if (!response.ok) throw new Error('Error al cargar el catálogo');
                return response.text();
            })
            .then(function (html) {
                grid.innerHTML = html;
                history.pushState(null, '', indexUrl);
            })
            .catch(function () {
                grid.innerHTML = '<div class="alert alert-danger">No se pudo cargar el catálogo. Intenta de nuevo.</div>';
            })
            .finally(function () {
                grid.removeAttribute('aria-busy');
            });
    }

    function aplicarFiltrosActuales() {
        cargarGrid('/Catalogo?' + buildQueryStringFromForm());
    }

    var aplicarConDebounceTexto = debounce(aplicarFiltrosActuales, 400);
    var aplicarConDebouncePrecio = debounce(aplicarFiltrosActuales, 500);

    busqueda.addEventListener('input', aplicarConDebounceTexto);
    precioMin.addEventListener('input', aplicarConDebouncePrecio);
    precioMax.addEventListener('input', aplicarConDebouncePrecio);
    categoria.addEventListener('change', aplicarFiltrosActuales);
    marca.addEventListener('change', aplicarFiltrosActuales);

    form.addEventListener('submit', function (e) {
        e.preventDefault();
        aplicarFiltrosActuales();
    });

    // Delegación de eventos: los links de paginación se re-crean en cada reemplazo del grid.
    grid.addEventListener('click', function (e) {
        var link = e.target.closest('.page-link');
        if (!link) return;
        e.preventDefault();
        cargarGrid(link.getAttribute('href'));
        var inicio = document.getElementById('catalogo');
        if (inicio) inicio.scrollIntoView({ behavior: 'smooth', block: 'start' });
    });

    // Chips de categoría: atajo visual sobre el <select> de categoría del sidebar.
    var chips = document.getElementById('chips-categoria');

    function marcarChipActivo() {
        if (!chips) return;
        chips.querySelectorAll('.chip').forEach(function (chip) {
            var activo = (chip.getAttribute('data-categoria') || '') === (categoria.value || '');
            chip.classList.toggle('active', activo);
            chip.setAttribute('aria-pressed', activo ? 'true' : 'false');
        });
    }

    if (chips) {
        chips.addEventListener('click', function (e) {
            var chip = e.target.closest('.chip');
            if (!chip) return;
            categoria.value = chip.getAttribute('data-categoria') || '';
            categoria.dispatchEvent(new Event('change'));
        });
        categoria.addEventListener('change', marcarChipActivo);
    }

    function sincronizarSidebarConQueryString(queryString) {
        var params = new URLSearchParams(queryString);
        busqueda.value = params.get('Busqueda') || '';
        categoria.value = params.get('CategoriaId') || '';
        marca.value = params.get('MarcaId') || '';
        precioMin.value = params.get('PrecioMin') || '';
        precioMax.value = params.get('PrecioMax') || '';
        marcarChipActivo();
    }

    window.addEventListener('popstate', function () {
        sincronizarSidebarConQueryString(window.location.search);
        cargarGrid(window.location.pathname + window.location.search);
    });
})();
