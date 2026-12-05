(function () {
  if (window.__komgaJfInjected) return;
  window.__komgaJfInjected = true;

  var NAV_ID = 'komga-jf-nav-item';
  var HEADER_BTN_ID = 'komga-jf-header-btn';
  var DRAWER_ITEM_ID = 'komga-jf-modern-drawer-item';
  var USER_MENU_ITEM_ID = 'komga-jf-user-menu-item';
  var RIGHT_RAIL_ID = 'komga-jf-right-rail';
  var CONTAINER_ID = 'komga-jf-frame-container';
  var HASH_ROUTE = '#/komga';
  var label = '漫画 / Komga';
  var placement = 'right';

  try {
    fetch('/komga/api/plugin/sidebar-meta')
      .then(function (r) { return r.ok ? r.json() : null; })
      .then(function (data) {
        if (data && data.label) {
          label = data.label;
        }
        if (data && data.placement) {
          placement = data.placement;
        }
        updateLabels();
        injectAll();
      })
      .catch(function () {});
  } catch (e) {}

  function removeEl(id) {
    var el = document.getElementById(id);
    if (el) el.remove();
  }

  function updateLabels() {
    var legacyText = document.querySelector('#' + NAV_ID + ' .navMenuOptionText');
    if (legacyText) legacyText.textContent = label;
    var headerText = document.querySelector('#' + HEADER_BTN_ID + ' .komga-jf-btn-label');
    if (headerText) headerText.textContent = label;
    var drawerText = document.querySelector('#' + DRAWER_ITEM_ID + ' .MuiListItemText-primary');
    if (drawerText) drawerText.textContent = label;
    var menuText = document.querySelector('#' + USER_MENU_ITEM_ID + ' .MuiListItemText-root');
    if (menuText) menuText.textContent = label;
    var railText = document.querySelector('#' + RIGHT_RAIL_ID + ' .komga-jf-rail-label');
    if (railText) railText.textContent = label;
  }

  function isLoggedIn() {
    try {
      if (window.ApiClient && typeof window.ApiClient.accessToken === 'function' && window.ApiClient.accessToken()) {
        return true;
      }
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

  function isKomgaHash() {
    return window.location.hash === HASH_ROUTE || window.location.hash.indexOf('#/komga?') === 0;
  }

  function isVideoPlayerRoute() {
    var h = window.location.hash || '';
    var p = window.location.pathname || '';
    return h.indexOf('#/video') === 0 || p.indexOf('/video') >= 0;
  }

  function closeKomgaFrame() {
    var container = document.getElementById(CONTAINER_ID);
    if (container) {
      container.style.display = 'none';
    }
    var nav = document.getElementById(NAV_ID);
    if (nav) nav.classList.remove('navMenuOption-selected');
    var hdr = document.getElementById(HEADER_BTN_ID);
    if (hdr) hdr.style.backgroundColor = 'rgba(255,255,255,0.06)';
  }

  function ensureKomgaFrame(visible) {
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
        'z-index: 1500',
        'background: #121212',
        'display: ' + (visible ? 'flex' : 'none'),
        'flex-direction: column',
      ].join(';');

      var backBtn = document.createElement('button');
      backBtn.type = 'button';
      backBtn.textContent = '← 返回 Jellyfin';
      backBtn.title = '返回 Jellyfin 主界面';
      backBtn.style.cssText = [
        'position: fixed',
        'bottom: 16px',
        'right: 16px',
        'z-index: 1505',
        'padding: 7px 14px',
        'border-radius: 999px',
        'border: 1px solid rgba(255,255,255,0.25)',
        'background: rgba(24,24,28,0.88)',
        'color: #fff',
        'font-size: 13px',
        'font-weight: 500',
        'cursor: pointer',
        'backdrop-filter: blur(8px)',
        'box-shadow: 0 4px 12px rgba(0,0,0,0.45)',
      ].join(';');
      backBtn.addEventListener('click', function () {
        closeKomgaFrame();
        if (isKomgaHash()) {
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
    } else if (visible) {
      container.style.display = 'flex';
    }
    return container;
  }

  function prewarmKomgaFrame() {
    if (document.getElementById(CONTAINER_ID)) return;
    if (!isLoggedIn() || isVideoPlayerRoute() || !document.body) return;
    ensureKomgaFrame(false);
  }

  function openKomgaFrame(updateHash) {
    if (!isLoggedIn()) {
      window.location.href = '/web/';
      return;
    }

    if (updateHash && !isKomgaHash()) {
      try {
        history.pushState({ komga: true }, '', window.location.pathname + window.location.search + HASH_ROUTE);
      } catch (e) {
        window.location.hash = HASH_ROUTE;
      }
    }

    ensureKomgaFrame(true);

    var nav = document.getElementById(NAV_ID);
    if (nav) nav.classList.add('navMenuOption-selected');
    var hdr = document.getElementById(HEADER_BTN_ID);
    if (hdr) hdr.style.backgroundColor = 'rgba(255,255,255,0.12)';
  }

  function createBookSvg() {
    return '<svg viewBox="0 0 24 24" width="20" height="20" fill="currentColor" aria-hidden="true" style="flex-shrink:0">' +
      '<path d="M21 5c-1.11-.35-2.33-.5-3.5-.5-1.95 0-4.05.4-5.5 1.5-1.45-1.1-3.55-1.5-5.5-1.5S2.45 4.9 1 6v14.65c0 .25.25.5.5.5.1 0 .15-.05.25-.05C3.1 20.45 5.05 20 6.5 20c1.95 0 4.05.4 5.5 1.5 1.35-.85 3.8-1.5 5.5-1.5 1.65 0 3.35.3 4.75 1.05.1.05.15.05.25.05.25 0 .5-.25.5-.5V6c-.6-.45-1.25-.75-2-1zm0 13.5c-1.1-.35-2.3-.5-3.5-.5-1.7 0-4.15.65-5.5 1.5V8c1.35-.85 3.8-1.5 5.5-1.5 1.2 0 2.4.15 3.5.5v11.5z"/>' +
      '</svg>';
  }

  function createHeaderButton() {
    var btn = document.createElement('button');
    btn.id = HEADER_BTN_ID;
    btn.type = 'button';
    btn.title = label;
    btn.style.cssText = [
      'display: inline-flex',
      'align-items: center',
      'gap: 6px',
      'padding: 6px 12px',
      'margin-left: 8px',
      'margin-right: 4px',
      'border: 1px solid rgba(255,255,255,0.22)',
      'border-radius: 8px',
      'background: rgba(255,255,255,0.08)',
      'color: inherit',
      'font: inherit',
      'font-size: 0.875rem',
      'font-weight: 500',
      'cursor: pointer',
      'white-space: nowrap',
      'transition: background-color 0.15s ease',
    ].join(';');
    btn.innerHTML = createBookSvg() + '<span class="komga-jf-btn-label"></span>';
    btn.querySelector('.komga-jf-btn-label').textContent = label;

    btn.addEventListener('mouseenter', function () {
      btn.style.backgroundColor = 'rgba(255,255,255,0.18)';
    });
    btn.addEventListener('mouseleave', function () {
      btn.style.backgroundColor = isKomgaHash() ? 'rgba(255,255,255,0.14)' : 'rgba(255,255,255,0.08)';
    });
    btn.addEventListener('click', function (e) {
      e.preventDefault();
      e.stopPropagation();
      openKomgaFrame(true);
    });
    return btn;
  }

  // 1. Jellyfin 12 Modern Top-Right AppBar (or Classic skinHeader headerRight) injection at far right
  function injectRightHeaderButton() {
    if (!isLoggedIn()) {
      removeEl(HEADER_BTN_ID);
      return;
    }
    if (document.getElementById(HEADER_BTN_ID)) return;

    var toolbar = document.querySelector('header.MuiAppBar-root .MuiToolbar-root, header .MuiToolbar-root');
    if (toolbar && toolbar.children && toolbar.children.length > 0) {
      var btn = createHeaderButton();
      // Place at the rightmost edge of the toolbar (right of Search & User Avatar)
      toolbar.appendChild(btn);
      return;
    }

    var legacyHeaderRight = document.querySelector('.skinHeader:not(.hide) .headerRight');
    if (legacyHeaderRight && window.getComputedStyle(legacyHeaderRight).display !== 'none') {
      legacyHeaderRight.appendChild(createHeaderButton());
    }
  }

  // 2. Jellyfin Top-Right User Menu (#app-user-menu) injection
  function injectRightUserMenuItem() {
    if (!isLoggedIn()) {
      removeEl(USER_MENU_ITEM_ID);
      return;
    }
    if (document.getElementById(USER_MENU_ITEM_ID)) return;

    var menuList = document.querySelector('#app-user-menu ul.MuiMenu-list');
    if (!menuList) return;

    var li = document.createElement('li');
    li.id = USER_MENU_ITEM_ID;
    li.tabIndex = -1;
    li.role = 'menuitem';
    li.className = 'MuiButtonBase-root MuiMenuItem-root MuiMenuItem-gutters';
    li.style.cssText = 'display:flex;align-items:center;gap:12px;padding:8px 16px;cursor:pointer;';
    li.innerHTML =
      '<div class="MuiListItemIcon-root" style="min-width:24px;display:inline-flex;color:inherit;">' + createBookSvg() + '</div>' +
      '<div class="MuiListItemText-root" style="font-size:1rem;"></div>';
    li.querySelector('.MuiListItemText-root').textContent = label;

    li.addEventListener('click', function (e) {
      e.preventDefault();
      e.stopPropagation();
      // Dismiss MUI menu backdrop if open
      var backdrop = document.querySelector('#app-user-menu .MuiBackdrop-root');
      if (backdrop) backdrop.click();
      openKomgaFrame(true);
    });

    // Insert before the last divider/logout section or at top after settings
    var items = menuList.querySelectorAll('li.MuiMenuItem-root');
    if (items.length >= 2 && items[1].nextSibling) {
      menuList.insertBefore(li, items[1].nextSibling);
    } else {
      menuList.appendChild(li);
    }
  }

  // 3. Optional docked right-edge quick rail (when placement === 'right-dock')
  function injectRightDockRail() {
    if (placement !== 'right-dock' || !isLoggedIn() || isVideoPlayerRoute()) {
      removeEl(RIGHT_RAIL_ID);
      return;
    }
    if (document.getElementById(RIGHT_RAIL_ID)) return;

    var rail = document.createElement('button');
    rail.id = RIGHT_RAIL_ID;
    rail.type = 'button';
    rail.title = label;
    rail.style.cssText = [
      'position: fixed',
      'right: 0',
      'top: 50%',
      'transform: translateY(-50%)',
      'z-index: 1200',
      'display: flex',
      'flex-direction: column',
      'align-items: center',
      'gap: 6px',
      'padding: 12px 8px',
      'border: 1px solid rgba(255,255,255,0.2)',
      'border-right: none',
      'border-radius: 12px 0 0 12px',
      'background: rgba(24,24,28,0.86)',
      'color: #fff',
      'cursor: pointer',
      'backdrop-filter: blur(8px)',
      'box-shadow: -2px 4px 14px rgba(0,0,0,0.4)',
      'writing-mode: vertical-rl',
      'font-size: 12px',
      'font-weight: 500',
    ].join(';');
    rail.innerHTML = createBookSvg() + '<span class="komga-jf-rail-label"></span>';
    rail.querySelector('.komga-jf-rail-label').textContent = label;

    rail.addEventListener('click', function (e) {
      e.preventDefault();
      e.stopPropagation();
      openKomgaFrame(true);
    });

    if (document.body) {
      document.body.appendChild(rail);
    }
  }

  // 4. Optional left drawer items (ONLY when placement === 'left')
  function injectModernDrawerItem() {
    if (placement !== 'left' || !isLoggedIn()) {
      removeEl(DRAWER_ITEM_ID);
      return;
    }
    if (document.getElementById(DRAWER_ITEM_ID)) return;

    var drawerPaper = document.querySelector('.MuiDrawer-paper');
    if (!drawerPaper) return;
    var lists = drawerPaper.querySelectorAll('ul.MuiList-root');
    if (!lists || lists.length === 0) return;

    var targetList = lists[0];
    var li = document.createElement('li');
    li.id = DRAWER_ITEM_ID;
    li.className = 'MuiListItem-root MuiListItem-gutters';
    li.style.padding = '0';

    var a = document.createElement('a');
    a.href = HASH_ROUTE;
    a.className = 'MuiButtonBase-root MuiListItemButton-root MuiListItemButton-gutters';
    a.style.cssText = 'display:flex;align-items:center;width:100%;padding:8px 16px;color:inherit;text-decoration:none;cursor:pointer;';
    a.innerHTML =
      '<div class="MuiListItemIcon-root" style="min-width:56px;display:inline-flex;color:inherit;">' + createBookSvg() + '</div>' +
      '<div class="MuiListItemText-root"><span class="MuiTypography-root MuiListItemText-primary"></span></div>';
    a.querySelector('.MuiListItemText-primary').textContent = label;

    a.addEventListener('click', function (e) {
      e.preventDefault();
      e.stopPropagation();
      openKomgaFrame(true);
    });

    li.appendChild(a);
    targetList.appendChild(li);
  }

  function injectLegacyNavItem() {
    if (placement !== 'left' || !isLoggedIn()) {
      removeEl(NAV_ID);
      return;
    }
    if (document.getElementById(NAV_ID)) return;

    var legacyDrawer = document.querySelector('.mainDrawer:not(.hide)');
    if (!legacyDrawer) return;
    var style = window.getComputedStyle(legacyDrawer);
    if (style.display === 'none') return;

    var drawerContainer =
      legacyDrawer.querySelector('.libraryMenuOptions') ||
      legacyDrawer.querySelector('.mainDrawer-scrollContainer');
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

    drawerContainer.appendChild(btn);
  }

  function injectAll() {
    injectRightHeaderButton();
    injectRightUserMenuItem();
    injectRightDockRail();
    injectModernDrawerItem();
    injectLegacyNavItem();
  }

  function syncRouteState() {
    if (isKomgaHash()) {
      openKomgaFrame(false);
    } else {
      closeKomgaFrame();
    }
    injectRightDockRail();
  }

  window.addEventListener('hashchange', syncRouteState);
  window.addEventListener('popstate', syncRouteState);

  var observer = new MutationObserver(function () {
    injectAll();
  });

  function start() {
    injectAll();
    syncRouteState();
    if (document.body) {
      observer.observe(document.body, { childList: true, subtree: true });
    }
    var ticks = 0;
    var timer = setInterval(function () {
      injectAll();
      if (ticks === 3 || ticks === 10) {
        prewarmKomgaFrame();
      }
      ticks++;
      if (ticks >= 30) clearInterval(timer);
    }, 500);
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', start);
  } else {
    start();
  }
})();
