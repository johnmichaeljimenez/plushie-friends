(() => {
  const stateEl = document.querySelector('[data-hud="state"]');
  const scoreEl = document.querySelector('[data-hud="score"]');

  let state = 'loading';
  let score = 0;

  const render = () => {
    if (stateEl) stateEl.textContent = state;
    if (scoreEl) scoreEl.textContent = String(score);
  };
  render();

  Yesod.on('setstate', (args) => {
    state = args;
    render();
  });

  Yesod.on('updatescore', (args) => {
    const parsed = Number.parseInt(args, 10);
    score = Number.isNaN(parsed) ? 0 : parsed;
    render();
  });
})();
