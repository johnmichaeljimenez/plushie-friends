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
  const instructionEl = document.querySelector('.ingame-instruction');
  const shakeControlEl = document.querySelector('.shake-control');

  function showDropHint() {
    if (instructionEl) instructionEl.hidden = false;
    if (shakeControlEl) shakeControlEl.hidden = true;
  }

  function showShakeControl() {
    if (instructionEl) instructionEl.hidden = true;
    if (shakeControlEl) shakeControlEl.hidden = false;
  }

  showDropHint();

  let state = 'loading';
  const setState = (next) => {
    state = next || '';
    if (state === 'ingame') {
      resetProgressionLocks();
      showDropHint();
    }
    if (state !== 'ingame') {
      document.querySelectorAll('.score-pop').forEach((el) => el.remove());
    }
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

  const progressionSteps = Array.from(document.querySelectorAll('.blob-step[data-blob]'));
  let latestUnlockedBlob = 4;

  function refreshProgressionLocks() {
    for (const el of progressionSteps) {
      const index = Number.parseInt(el.dataset.blob || '', 10);
      if (!Number.isNaN(index)) {
        el.classList.toggle('locked', index > latestUnlockedBlob);
      }
    }
  }

  function resetProgressionLocks() {
    latestUnlockedBlob = 4;
    refreshProgressionLocks();
  }

  function unlockBlob(raw) {
    const index = Number.parseInt(raw, 10);
    if (Number.isNaN(index) || index <= latestUnlockedBlob) return;
    latestUnlockedBlob = index;
    refreshProgressionLocks();
  }

  refreshProgressionLocks();

  const musicToggle = document.getElementById('music-toggle');
  const bgmAudio = document.getElementById('bgm');
  const BGM_VOLUME = 0.6;
  let musicMuted = false;
  let bgmReady = false;

  function setMusicMutedUi(muted) {
    musicMuted = muted;
    if (!musicToggle) return;
    musicToggle.classList.toggle('muted', muted);
    musicToggle.setAttribute('aria-pressed', muted ? 'true' : 'false');
    const label = muted ? 'Unmute music' : 'Mute music';
    musicToggle.setAttribute('aria-label', label);
    musicToggle.title = label;
  }

  function tryPlayBgm() {
    if (!bgmAudio) return;
    bgmAudio.loop = true;
    bgmAudio.volume = BGM_VOLUME;
    bgmAudio.muted = musicMuted;
    const playPromise = bgmAudio.play();
    if (playPromise && typeof playPromise.catch === 'function') {
      playPromise.catch(() => {});
    }
  }

  function removeBgmUnlockListeners() {
    window.removeEventListener('pointerdown', unlockBgm, true);
    window.removeEventListener('keydown', unlockBgm, true);
    window.removeEventListener('touchstart', unlockBgm, true);
  }

  function unlockBgm() {
    if (!bgmAudio || !bgmReady) return;
    if (bgmAudio.paused) tryPlayBgm();
    if (!bgmAudio.paused) removeBgmUnlockListeners();
  }

  function startBgmAfterLoading() {
    if (!bgmAudio || bgmReady) return;
    bgmReady = true;
    tryPlayBgm();
  }

  if (bgmAudio) {
    bgmAudio.loop = true;
    bgmAudio.volume = BGM_VOLUME;
    bgmAudio.muted = false;
    bgmAudio.addEventListener('playing', removeBgmUnlockListeners, { once: true });
    window.addEventListener('pointerdown', unlockBgm, { capture: true, passive: true });
    window.addEventListener('keydown', unlockBgm, { capture: true });
    window.addEventListener('touchstart', unlockBgm, { capture: true, passive: true });
  }

  const loadingOverlay = document.getElementById('loading');
  if (!loadingOverlay || loadingOverlay.hidden) {
    startBgmAfterLoading();
  } else {
    window.addEventListener('yesod:ready', startBgmAfterLoading, { once: true });
  }

  setMusicMutedUi(false);

  musicToggle?.addEventListener('keydown', (event) => {
    if (event.code === 'Space' || event.key === ' ') {
      event.preventDefault();
    }
  });

  musicToggle?.addEventListener('click', (event) => {
    event.preventDefault();
    event.stopPropagation();
    event.currentTarget.blur();
    const nextMuted = !musicMuted;
    setMusicMutedUi(nextMuted);
    if (bgmAudio) {
      bgmAudio.muted = nextMuted;
      if (bgmReady && bgmAudio.paused) tryPlayBgm();
    }
  });

  const showMergeScore = (rawArgs) => {
    const [scoreRaw, xRaw, yRaw] = String(rawArgs || '').trim().split(/\s+/);
    const score = Number.parseInt(scoreRaw, 10);
    const x = Number.parseFloat(xRaw);
    const y = Number.parseFloat(yRaw);
    if (!Number.isFinite(score) || !Number.isFinite(x) || !Number.isFinite(y)) return;

    const config = globalThis.Yesod?.config;
    const virtualWidth = config?.virtualWidth || 1080;
    const clX = Math.min(Math.max(x, 170), virtualWidth - 170);
    const clY = Math.min(Math.max(y, 560), 1700);

    const pop = document.createElement('div');
    pop.className = 'score-pop pf-text pf-text--number pf-text--lg';
    pop.textContent = `+${score}`;
    pop.dataset.text = pop.textContent;
    pop.style.left = `${clX}px`;
    pop.style.top = `${clY}px`;
    pop.addEventListener('animationend', () => pop.remove(), { once: true });
    (screens.ingame || document.body).appendChild(pop);
  };

  const shakeToggle = document.getElementById('shake-toggle');
  const shakeLabelEl = document.getElementById('shake-label');
  const shakeChargesEl = document.getElementById('shake-charges');
  const canvasEl = document.getElementById('canvas');
  let shakeCharges = 0;
  let shakeCooldown = 0;
  let shakeCooldownTotal = 10;

  function updateShakeUi() {
    const total = Math.max(1, shakeCooldownTotal);
    const available = shakeCharges > 0 && shakeCooldown <= 0;
    const remainingDrops = Math.max(0, shakeCooldown);

    if (shakeToggle) {
      shakeToggle.classList.toggle('ready', available);
      shakeToggle.classList.toggle('cooldown', shakeCharges > 0 && remainingDrops > 0);
      shakeToggle.classList.toggle('empty', shakeCharges <= 0);
      shakeToggle.disabled = !available;

      let progress = 0;
      if (shakeCharges > 0) {
        progress = available
          ? 1
          : Math.min(1, Math.max(0, (total - remainingDrops) / total));
      }
      shakeToggle.style.setProperty('--shake-progress', `${Math.round(progress * 100)}%`);

      let label = 'Shake box';
      if (shakeCharges <= 0) {
        label = 'No shake charges left';
      } else if (remainingDrops > 0) {
        label = `Shake box available in ${remainingDrops} ${remainingDrops === 1 ? 'drop' : 'drops'}`;
      } else {
        label = 'Shake box ready';
      }
      shakeToggle.setAttribute('aria-label', label);
      shakeToggle.title = label;
    }

    if (shakeLabelEl) {
      if (shakeCharges <= 0) {
        shakeLabelEl.textContent = 'NO SHAKES LEFT';
      } else if (remainingDrops > 0) {
        shakeLabelEl.textContent = `${remainingDrops} ${remainingDrops === 1 ? 'drop' : 'drops'} before shake`;
      } else {
        shakeLabelEl.textContent = 'SHAKE BOX!';
      }
    }

    if (shakeChargesEl) {
      shakeChargesEl.textContent = `Shakes left: ${shakeCharges}`;
    }
  }

  function setShakeData(rawArgs) {
    const [chargesRaw, cooldownRaw, totalRaw] = String(rawArgs || '')
      .trim()
      .split(/\s+/);
    const charges = Number.parseInt(chargesRaw, 10);
    const cooldown = Number.parseInt(cooldownRaw, 10);
    const total = Number.parseInt(totalRaw, 10);
    if (Number.isFinite(charges)) shakeCharges = charges;
    if (Number.isFinite(cooldown)) shakeCooldown = cooldown;
    if (Number.isFinite(total) && total > 0) shakeCooldownTotal = total;
    updateShakeUi();
  }

  function playShakeFx() {
    if (!canvasEl) return;
    canvasEl.classList.remove('box-shaking');
    void canvasEl.offsetWidth;
    canvasEl.classList.add('box-shaking');
  }

  canvasEl?.addEventListener('animationend', (event) => {
    if (event.animationName === 'box-shake') {
      canvasEl.classList.remove('box-shaking');
    }
  });

  updateShakeUi();

  shakeToggle?.addEventListener('keydown', (event) => {
    if (event.code === 'Space' || event.key === ' ') {
      event.preventDefault();
    }
  });

  shakeToggle?.addEventListener('click', (event) => {
    event.preventDefault();
    event.stopPropagation();
    event.currentTarget.blur();
    if (shakeCharges <= 0 || shakeCooldown > 0) return;
    globalThis.Yesod?.call?.('SHAKE:USE', '');
  });

  Yesod.on('firstdrop', showShakeControl);
  Yesod.on('shakedata', setShakeData);
  Yesod.on('shakefx', playShakeFx);
  Yesod.on('unlockblob', unlockBlob);
  Yesod.on('mergescore', showMergeScore);
  Yesod.on('setstate', setState);
  Yesod.on('updatescore', (args) => setStat('score', args));
  Yesod.on('updatetopscore', (args) => setStat('topscore', args));
  Yesod.on('updatecombo', (args) => setStat('combo', args));
  Yesod.on('updatemaxcombo', (args) => setStat('maxcombo', args));
  Yesod.on('updatetopcombo', (args) => setStat('topcombo', args));
})();
