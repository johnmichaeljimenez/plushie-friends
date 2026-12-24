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

  const lastStats = {};
  const bumpTimers = new WeakMap();

  const bumpElement = (el) => {
    if (!el.closest('.screen.active')) return;
    el.classList.remove('stat-bump');
    void el.offsetWidth;
    el.classList.add('stat-bump');
    const timer = bumpTimers.get(el);
    if (timer) clearTimeout(timer);
    bumpTimers.set(
      el,
      setTimeout(() => el.classList.remove('stat-bump'), 320)
    );
  };

  const setStat = (name, raw) => {
    const parsed = Number.parseInt(raw, 10);
    const value = Number.isNaN(parsed) ? 0 : Math.max(0, parsed);
    const hadPrevious = Object.prototype.hasOwnProperty.call(lastStats, name);
    const previous = lastStats[name];
    const changed = hadPrevious && previous !== value;
    const shouldBump = changed && !(name === 'combo' && value < previous);
    lastStats[name] = value;

    for (const el of statEls[name] || []) {
      if (el.textContent === String(value)) continue;
      el.textContent = String(value);
      if (shouldBump) bumpElement(el);
    }
  };

  for (const name of Object.keys(statEls)) setStat(name, '0');

  // Spawnable blobs (frog through cow) are always available; higher tiers unlock
  // once they exist during this browser session.
  const progressionSteps = Array.from(document.querySelectorAll('.blob-step[data-blob]'));
  let latestUnlockedBlob = 4;

  const refreshProgressionLocks = () => {
    for (const el of progressionSteps) {
      const index = Number.parseInt(el.dataset.blob || '', 10);
      if (!Number.isNaN(index)) {
        el.classList.toggle('locked', index > latestUnlockedBlob);
      }
    }
  };
  refreshProgressionLocks();

  const unlockBlob = (raw) => {
    const index = Number.parseInt(raw, 10);
    if (Number.isNaN(index) || index <= latestUnlockedBlob) return;
    latestUnlockedBlob = index;
    refreshProgressionLocks();
  };

  Yesod.on('unlockblob', unlockBlob);
  Yesod.on('setstate', setState);
  Yesod.on('updatescore', (args) => setStat('score', args));
  Yesod.on('updatetopscore', (args) => setStat('topscore', args));
  Yesod.on('updatecombo', (args) => setStat('combo', args));
  Yesod.on('updatemaxcombo', (args) => setStat('maxcombo', args));
  Yesod.on('updatetopcombo', (args) => setStat('topcombo', args));
})();
