(() => {
  const syncPfText = (el) => {
    const text = el.textContent ?? '';
    if (el.dataset.text !== text) {
      el.dataset.text = text;
    }
  };

  const scanPfText = (root) => {
    if (!root || root.nodeType !== Node.ELEMENT_NODE) return;
    if (root.matches('.pf-text')) syncPfText(root);
    root.querySelectorAll('.pf-text').forEach(syncPfText);
  };

  if (document.body) {
    scanPfText(document.body);

    const pfTextObserver = new MutationObserver((mutations) => {
      for (const mutation of mutations) {
        if (mutation.type === 'characterData') {
          const el = mutation.target.parentElement?.closest?.('.pf-text');
          if (el) syncPfText(el);
          continue;
        }

        if (mutation.type === 'childList') {
          const target = mutation.target;
          const container =
            target.nodeType === Node.ELEMENT_NODE
              ? target.closest?.('.pf-text')
              : target.parentElement?.closest?.('.pf-text');
          if (container) syncPfText(container);

          for (const node of mutation.addedNodes) {
            if (node.nodeType === Node.ELEMENT_NODE) scanPfText(node);
          }
        }
      }
    });

    pfTextObserver.observe(document.body, {
      subtree: true,
      childList: true,
      characterData: true,
    });
  }

  const screens = {
    splash: document.getElementById('splash'),
    ingame: document.getElementById('ingame'),
    end: document.getElementById('end'),
  };

  let state = 'loading';
  const setState = (next) => {
    state = next || '';
    for (const [name, el] of Object.entries(screens)) {
      if (el) el.classList.toggle('active', name === state);
    }
  };

  const statEls = {};
  for (const name of ['score', 'topscore', 'combo', 'maxcombo', 'topcombo']) {
    statEls[name] = Array.from(document.querySelectorAll(`[data-stat="${name}"]`));
  }

  const setStat = (name, raw) => {
    const parsed = Number.parseInt(raw, 10);
    const value = Number.isNaN(parsed) ? 0 : Math.max(0, parsed);
    for (const el of statEls[name] || []) {
      el.textContent = String(value);
    }
  };

  for (const name of Object.keys(statEls)) setStat(name, '0');

  Yesod.on('setstate', setState);
  Yesod.on('updatescore', (args) => setStat('score', args));
  Yesod.on('updatetopscore', (args) => setStat('topscore', args));
  Yesod.on('updatecombo', (args) => setStat('combo', args));
  Yesod.on('updatemaxcombo', (args) => setStat('maxcombo', args));
  Yesod.on('updatetopcombo', (args) => setStat('topcombo', args));
})();
