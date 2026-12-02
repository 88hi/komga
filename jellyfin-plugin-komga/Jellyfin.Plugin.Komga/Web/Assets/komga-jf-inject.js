(function () {
  if (window.__komgaJfInjected) return;
  window.__komgaJfInjected = true;

  var NAV_ID = 'komga-jf-nav-item';
  var CONTAINER_ID = 'komga-jf-frame-container';
  var HASH_ROUTE = '#/komga';
  var label = '漫画 / Komga';

  // Fetch configured label optionally
  try {
    fetch('/komga/api/plugin/sidebar-meta')
      .then(function (r) { return r.ok ? r.json() : null; })
      .then(function (data) {
        if (data && data.label) {
          label = data.label;
          var textEl = document.querySelector('#' + NAV_ID + ' .navMenuOptionText');
          if (textEl) textEl.textContent = label;
        }
      })
      .catch(function () {});
  } catch (e) {}

  function isLoggedIn() {
    try {
      var raw = localStorage.getItem('jellyfin_credentials');
      if (!raw) return false;
      var parsed = JSON.parse(raw);
      return Array.isArray(parsed.Servers) && parsed.Servers.some(function (s) {
        return !!(s && s.AccessToken);
      });
    } catch (e) {
      return false;
    }
  }

  function closeKomgaFrame() {
    var container = document.getElementById(CONTAINER_ID);
    if (container) {
      container.style.display = 'none';
    }
    var nav = document.getElementById(NAV_ID);
    if (nav) nav.classList.remove('navMenuOption-selected');
  }

  function openKomgaFrame(updateHash) {
    if (!isLoggedIn()) {
      window.location.hash = '#/login.html';
      return;
    }

    if (updateHash && window.location.hash !== HASH_ROUTE) {
      try {
        history.pushState({ komga: true }, '', window.location.pathname + window.location.search + HASH_ROUTE);
      } catch (e) {
        window.location.hash = HASH_ROUTE;
      }
    }

    var container = document.getElementById(CONTAINER_ID);
    if (!container) {
      container = document.createElement('div');
      container.id = CONTAINER_ID;
      container.style.cssText = [
        'position: fixed',
        'top: 0',
        'left: 0',
        'right: 0',
        'bottom: 0',
        'z-index: 1090',
        'background: #121212',
        'display: flex',
        'flex-direction: column',
      ].join(';');

      // Subtle floating return pill to jump back to Jellyfin home anytime
      var backBtn = document.createElement('button');
      backBtn.type = 'button';
      backBtn.textContent = '← 返回 Jellyfin';
      backBtn.title = '返回 Jellyfin 主界面';
      backBtn.style.cssText = [
        'position: fixed',
        'bottom: 14px',
        'right: 16px',
        'z-index: 1095',
        'padding: 6px 12px',
        'border-radius: 999px',
        'border: 1px solid rgba(255,255,255,0.2)',
        'background: rgba(24,24,28,0.85)',
        'color: #fff',
        'font-size: 12px',
        'cursor: pointer',
        'backdrop-filter: blur(8px)',
        'box-shadow: 0 2px 10px rgba(0,0,0,0.4)',
      ].join(';');
      backBtn.addEventListener('click', function () {
        closeKomgaFrame();
        if (window.location.hash === HASH_ROUTE) {
          history.back();
        }
      });

      var iframe = document.createElement('iframe');
      iframe.src = '/komga/';
      iframe.title = 'Komga';
      iframe.allowFullscreen = true;
      iframe.style.cssText = 'width: 100%; height: 100%; border: 0; flex: 1;';

      container.appendChild(iframe);
      container.appendChild(backBtn);
      document.body.appendChild(container);
    } else {
      container.style.display = 'flex';
    }

    var nav = document.getElementById(NAV_ID);
    if (nav) nav.classList.add('navMenuOption-selected');

    // Close Jellyfin mobile drawer if open
    var drawer = document.querySelector('.mainDrawer.drawer-open');
    if (drawer) {
      var backdrop = document.querySelector('.mainDrawer-backdrop');
      if (backdrop) backdrop.click();
    }
  }

  function injectNavItem() {
    if (document.getElementById(NAV_ID)) return;

    // Jellyfin Web drawer sections (supports 10.10 / 10.11 / 12.x)
    var drawerContainer =
      document.querySelector('.mainDrawer-scrollContainer .libraryMenuOptions') ||
      document.querySelector('.mainDrawer-scrollContainer .drawerSection') ||
      document.querySelector('.mainDrawer-scrollContainer') ||
      document.querySelector('[data-testid="sidebar"] nav');

    if (!drawerContainer) return;

    var btn = document.createElement('a');
    btn.id = NAV_ID;
    btn.href = HASH_ROUTE;
    btn.className = 'navMenuOption emby-button';
    btn.style.cursor = 'pointer';
    btn.innerHTML =
      '<span class="material-icons navMenuOptionIcon" aria-hidden="true">menu_book</span>' +
      '<span class="navMenuOptionText"></span>';
    btn.querySelector('.navMenuOptionText').textContent = label;

    btn.addEventListener('click', function (e) {
      e.preventDefault();
      e.stopPropagation();
      openKomgaFrame(true);
    });

    // When clicking any other Jellyfin nav item, close the Komga overlay
    var parentDrawer = document.querySelector('.mainDrawer-scrollContainer');
    if (parentDrawer && !parentDrawer.__komgaBound) {
      parentDrawer.__komgaBound = true;
      parentDrawer.addEventListener('click', function (ev) {
        var target = ev.target && ev.target.closest ? ev.target.closest('a,button') : null;
        if (target && target.id !== NAV_ID) {
          closeKomgaFrame();
        }
      });
    }

    drawerContainer.appendChild(btn);
  }

  function syncRouteState() {
    if (window.location.hash === HASH_ROUTE) {
      openKomgaFrame(false);
    } else {
      closeKomgaFrame();
    }
  }

  window.addEventListener('hashchange', syncRouteState);
  window.addEventListener('popstate', syncRouteState);

  var observer = new MutationObserver(function () {
    injectNavItem();
  });

  function start() {
    injectNavItem();
    syncRouteState();
    if (document.body) {
      observer.observe(document.body, { childList: true, subtree: true });
    }
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', start);
  } else {
    start();
  }
})();
