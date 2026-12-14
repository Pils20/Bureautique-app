// Terminal intégré de BlopbLauncher : un xterm.js par onglet, relié au C# par les messages WebView2.
// C# → JS : init, open, show, out, exit, paste, focus, clear, close, font
// JS → C# : ready, in, resize, copy, paste, font
(() => {
  'use strict';
  const wv = window.chrome && window.chrome.webview;
  const send = (m) => { if (wv) wv.postMessage(m); };
  const host = document.getElementById('host');
  const sessions = new Map();
  let active = null;
  let fontSize = 14;
  let build = 22621;

  const theme = {
    background: '#0e0e16', foreground: '#e8e8f0',
    cursor: '#b59cff', cursorAccent: '#0e0e16',
    selectionBackground: 'rgba(139,92,246,0.42)', selectionInactiveBackground: 'rgba(139,92,246,0.22)',
    black: '#1b1b26', red: '#f0707a', green: '#8fd694', yellow: '#f2cc6b',
    blue: '#7aa7ff', magenta: '#c49cff', cyan: '#6fd3e0', white: '#d6d6e2',
    brightBlack: '#6b6b80', brightRed: '#ff8f97', brightGreen: '#a9eeae', brightYellow: '#ffdf8a',
    brightBlue: '#9cbfff', brightMagenta: '#dcbfff', brightCyan: '#94e6f0', brightWhite: '#ffffff',
  };

  function create(id) {
    if (sessions.has(id)) return sessions.get(id);
    const div = document.createElement('div');
    div.className = 'pane';
    host.appendChild(div);

    const term = new Terminal({
      fontFamily: '"Cascadia Mono", "Cascadia Code", Consolas, "Courier New", monospace',
      fontSize, lineHeight: 1.12, letterSpacing: 0,
      cursorBlink: true, cursorStyle: 'bar', cursorWidth: 2,
      scrollback: 10000, allowProposedApi: true, allowTransparency: false,
      smoothScrollDuration: 0, minimumContrastRatio: 1, drawBoldTextInBrightColors: false,
      windowsPty: { backend: 'conpty', buildNumber: build },
      theme,
    });
    const fit = new FitAddon.FitAddon();
    term.loadAddon(fit);
    try {
      term.loadAddon(new Unicode11Addon.Unicode11Addon());
      term.unicode.activeVersion = '11'; // largeur correcte des emojis et symboles de Claude Code
    } catch (e) { /* sans gravité */ }
    term.open(div);
    try {
      const gl = new WebglAddon.WebglAddon();
      gl.onContextLoss(() => gl.dispose()); // retombe sur le rendu normal
      term.loadAddon(gl);
    } catch (e) { /* pas de WebGL : rendu DOM */ }

    term.onData((d) => send({ t: 'in', id, d }));
    term.onBinary((d) => send({ t: 'in', id, d, b: true }));
    term.onResize(({ cols, rows }) => send({ t: 'resize', id, c: cols, r: rows }));
    term.attachCustomKeyEventHandler((e) => keys(e, term, id));

    // Clic droit comme Windows Terminal : copie s'il y a une sélection, sinon colle.
    div.addEventListener('contextmenu', (e) => {
      e.preventDefault();
      if (term.hasSelection()) copy(term); else send({ t: 'paste', id });
    });
    // Ctrl + molette : taille du texte.
    div.addEventListener('wheel', (e) => {
      if (!e.ctrlKey) return;
      e.preventDefault();
      setFont(fontSize + (e.deltaY < 0 ? 1 : -1), true);
    }, { passive: false });

    const s = { id, term, fit, div };
    sessions.set(id, s);
    return s;
  }

  function copy(term) {
    const text = term.getSelection();
    if (text) send({ t: 'copy', d: text });
    term.clearSelection();
  }

  function keys(e, term, id) {
    if (e.type !== 'keydown') return true;
    const k = (e.key || '').toLowerCase();
    if (e.ctrlKey && !e.altKey) {
      // Ctrl+C : copie s'il y a une sélection, sinon envoie l'interruption normale.
      if (k === 'c' && (e.shiftKey || term.hasSelection())) { copy(term); e.preventDefault(); return false; }
      if (k === 'v') { send({ t: 'paste', id }); e.preventDefault(); return false; }
      if (k === '=' || k === '+') { setFont(fontSize + 1, true); e.preventDefault(); return false; }
      if (k === '-') { setFont(fontSize - 1, true); e.preventDefault(); return false; }
      if (k === '0') { setFont(14, true); e.preventDefault(); return false; }
    }
    if (e.shiftKey && !e.ctrlKey && !e.altKey && k === 'insert') { send({ t: 'paste', id }); e.preventDefault(); return false; }
    // Maj+Entrée : nouvelle ligne dans Claude Code (comme Alt+Entrée) au lieu d'envoyer le message.
    if (e.shiftKey && !e.ctrlKey && !e.altKey && k === 'enter') { send({ t: 'in', id, d: '\x1b\r' }); e.preventDefault(); return false; }
    return true;
  }

  function fitAll() {
    for (const s of sessions.values()) {
      try { s.fit.fit(); } catch (e) { }
    }
  }

  function setFont(size, notify) {
    size = Math.max(9, Math.min(28, Math.round(size)));
    if (size === fontSize) return;
    fontSize = size;
    for (const s of sessions.values()) s.term.options.fontSize = size;
    fitAll();
    if (notify) send({ t: 'font', d: size });
  }

  function show(id) {
    const s = create(id);
    for (const o of sessions.values()) o.div.classList.toggle('on', o === s);
    active = s;
    try { s.fit.fit(); } catch (e) { }
    send({ t: 'resize', id, c: s.term.cols, r: s.term.rows });
    s.term.focus();
  }

  let resizeTimer = 0;
  new ResizeObserver(() => {
    clearTimeout(resizeTimer);
    resizeTimer = setTimeout(fitAll, 40);
  }).observe(host);

  if (wv) {
    wv.addEventListener('message', (ev) => {
      const m = ev.data;
      if (!m || typeof m !== 'object') return;
      switch (m.t) {
        case 'init':
          if (m.build) build = m.build;
          if (m.font) setFont(m.font, false);
          break;
        case 'open': create(m.id); break;
        case 'show': show(m.id); break;
        case 'out': { const s = sessions.get(m.id); if (s) s.term.write(m.d); break; }
        case 'exit': {
          const s = sessions.get(m.id);
          if (s) s.term.write(`\r\n\x1b[90m[Session terminée · code ${m.code}] Ferme l'onglet ou relance.\x1b[0m\r\n`);
          break;
        }
        case 'paste': { const s = sessions.get(m.id); if (s && m.d) { s.term.paste(m.d); s.term.focus(); } break; }
        case 'focus': if (active) active.term.focus(); break;
        case 'clear': { const s = sessions.get(m.id); if (s) s.term.clear(); break; }
        case 'font': setFont(m.d, false); break;
        case 'close': {
          const s = sessions.get(m.id);
          if (s) { s.term.dispose(); s.div.remove(); sessions.delete(m.id); if (active === s) active = null; }
          break;
        }
      }
    });
  }

  send({ t: 'ready' });
})();
