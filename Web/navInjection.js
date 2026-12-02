(function () {
    'use strict';

    if (window.__ulNavInstalled) return;
    window.__ulNavInstalled = true;

    // Используем пользовательский маршрут #/home?unified=1 вместо админского #/configurationpage
    var TARGET_HASH = '#/home?unified=1';
    var LINK_TITLE = 'Все фильмы';
    var TAB_ID = 'ul-top-nav-link';
    var HOST_CONTAINER_ID = 'ul-unified-view-host';

    var cachedHost = null;
    var wasShown = false;

    function isUnifiedRoute() {
        return window.location.hash.indexOf('unified=1') !== -1;
    }

    function navigateToUnified(e) {
        e.preventDefault();
        e.stopPropagation();
        if (!isUnifiedRoute()) {
            window.location.hash = TARGET_HASH;
        }
        renderUnifiedView();
    }

    function emit(name) {
        try { window.dispatchEvent(new CustomEvent(name)); } catch (e) { }
    }

    // 1. Вставка кнопки «Все фильмы» первой среди библиотек в верхней панели
    function injectIntoTopBar() {
        var firstLibraryLink = document.querySelector('.MuiToolbar-root a[href*="topParentId="]')
            || document.querySelector('a[href*="topParentId="]');
        if (!firstLibraryLink || !firstLibraryLink.parentElement) return;
        var navContainer = firstLibraryLink.parentElement;

        // После выхода из плеера React пересоздаёт шапку — ссылка может быть удалена или оторвана
        var existing = document.getElementById(TAB_ID);
        if (existing && existing.isConnected && existing.parentElement === navContainer) return;
        if (existing && existing.parentNode) existing.parentNode.removeChild(existing);

        // Берём за образец неактивную кнопку (например, Favorites), чтобы не скопировать синий цвет
        var inactiveSample = document.querySelector('.MuiToolbar-root a.MuiButton-colorInherit[href*="topParentId="]')
            || document.querySelector('.MuiToolbar-root a.MuiButton-colorInherit[href*="#/home"]')
            || firstLibraryLink;

        var link = inactiveSample.cloneNode(true);
        link.id = TAB_ID;
        link.href = TARGET_HASH;

        // Убираем классы активного состояния (синего цвета) на случай, если образец всё же был активным
        link.className = link.className
            .replace(/\b(active|Mui-selected|MuiButton-textPrimary|MuiButton-colorPrimary)\b/g, '')
            .trim();
        if (link.className.indexOf('MuiButton-colorInherit') === -1) {
            link.className += ' MuiButton-textInherit MuiButton-colorInherit';
        }

        var ripple = link.querySelector('.MuiTouchRipple-root');
        if (ripple) ripple.remove();

        // Подставляем иконку фильма из firstLibraryLink
        var targetIcon = firstLibraryLink.querySelector('.MuiButton-icon');
        var clonedIcon = link.querySelector('.MuiButton-icon');
        if (targetIcon && clonedIcon) {
            clonedIcon.innerHTML = targetIcon.innerHTML;
        }

        var replacedText = false;
        for (var i = 0; i < link.childNodes.length; i++) {
            var node = link.childNodes[i];
            if (node.nodeType === Node.TEXT_NODE && node.textContent.trim().length > 0) {
                node.textContent = LINK_TITLE;
                replacedText = true;
                break;
            }
        }
        if (!replacedText) {
            link.appendChild(document.createTextNode(LINK_TITLE));
        }

        link.addEventListener('click', navigateToUnified);
        navContainer.insertBefore(link, firstLibraryLink);
    }

    // 2. Подсветка активной вкладки в верхней панели
    function updateActiveState() {
        var link = document.getElementById(TAB_ID);
        if (!link) return;
        var active = isUnifiedRoute();
        link.style.setProperty('color', active ? '#00a4dc' : 'inherit', 'important');
        link.classList.toggle('active', active);
    }

    // 3. Отрисовка каталога плагина внутри обычного пользовательского layout (без дашборда)
    function renderUnifiedView() {
        var activePage = document.querySelector('.mainAnimatedPages .page:not(.hide)')
            || document.querySelector('#indexPage');
        if (!activePage) return;

        if (!isUnifiedRoute()) {
            // Если ушли на обычную главную или другую вкладку — возвращаем штатный контент
            var existingHost = cachedHost || document.getElementById(HOST_CONTAINER_ID);
            if (existingHost) {
                existingHost.style.display = 'none';
            }
            for (var i = 0; i < activePage.children.length; i++) {
                var child = activePage.children[i];
                if (child.id !== HOST_CONTAINER_ID && child.dataset.ulHidden === '1') {
                    child.style.display = '';
                    delete child.dataset.ulHidden;
                }
            }
            if (wasShown) { wasShown = false; emit('ul:viewhidden'); }
            return;
        }

        // Скрываем стандартные блоки #indexPage (вкладки Главная / Избранное и секции)
        for (var j = 0; j < activePage.children.length; j++) {
            var el = activePage.children[j];
            if (el.id !== HOST_CONTAINER_ID && el.style.display !== 'none') {
                el.dataset.ulHidden = '1';
                el.style.display = 'none';
            }
        }

        // Сохраняем уже смонтированный каталог: повторный монтаж не перестраивает список
        var host = cachedHost || document.getElementById(HOST_CONTAINER_ID);
        if (!host) {
            host = document.createElement('div');
            host.id = HOST_CONTAINER_ID;
            // Отступ сверху, чтобы контент не заезжал под фиксированную верхнюю панель
            host.style.paddingTop = '2em';
        }
        cachedHost = host;
        if (host.parentElement !== activePage) activePage.appendChild(host);
        host.style.display = 'block';

        if (host.dataset.loaded === '1') {
            if (!wasShown) { wasShown = true; emit('ul:viewshown'); }
            return;
        }
        host.dataset.loaded = '1';
        host.innerHTML = '<div style="text-align:center;padding:3em;color:#999;">Загрузка каталога...</div>';

        fetch('/Plugin/UnifiedLibrary/Page?t=' + Date.now(), { cache: 'no-store' })
            .then(function (r) {
                if (!r.ok) throw new Error('HTTP ' + r.status);
                return r.text();
            })
            .then(function (html) {
                var parser = new DOMParser();
                var doc = parser.parseFromString(html, 'text/html');
                var externalRoot = doc.getElementById('UnifiedLibraryPage') || doc.body;

                host.innerHTML = '';

                var styles = doc.querySelectorAll('style');
                for (var s = 0; s < styles.length; s++) {
                    host.appendChild(styles[s].cloneNode(true));
                }

                var pageContainer = externalRoot.querySelector('.pageContainer');
                if (pageContainer) {
                    host.appendChild(pageContainer.cloneNode(true));
                } else {
                    host.innerHTML += externalRoot.innerHTML;
                }

                // Запускаем скрипты из unifiedPage.external.html
                var scripts = doc.querySelectorAll('script');
                for (var k = 0; k < scripts.length; k++) {
                    var newScript = document.createElement('script');
                    newScript.textContent = scripts[k].textContent;
                    host.appendChild(newScript);
                }

                if (!wasShown) { wasShown = true; emit('ul:viewshown'); }
            })
            .catch(function (e) {
                delete host.dataset.loaded;
                host.innerHTML = '<div style="text-align:center;padding:3em;color:#f66;">Ошибка загрузки: ' + e.message + '</div>';
            });
    }

    function tick() {
        injectIntoTopBar();
        updateActiveState();
        renderUnifiedView();
    }

    var observer = new MutationObserver(tick);
    observer.observe(document.body, { childList: true, subtree: true });
    window.addEventListener('hashchange', tick);
    window.addEventListener('popstate', tick);
    window.addEventListener('pageshow', tick);

    // Сторож: если шапку перерисовали без мутаций в наблюдаемом узле — восстанавливаем вкладку
    setInterval(function () {
        var link = document.getElementById(TAB_ID);
        if (!link || !link.isConnected) { tick(); return; }
        if (isUnifiedRoute() && (!cachedHost || !cachedHost.isConnected || cachedHost.style.display === 'none')) tick();
    }, 800);

    tick();
})();