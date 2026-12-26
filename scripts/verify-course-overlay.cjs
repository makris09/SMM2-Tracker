// Runs the actual overlay script with deterministic API, clock, and DOM substitutes.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const source = fs.readFileSync(path.join(__dirname, '../src/Smm2ChallengeTracker.App/Web/course-overlay.html'), 'utf8').match(/<script>([\s\S]*?)<\/script>/)[1];
const checks = {};
const base = () => ({
  Tracking: true, IsRunning: true, IsCourseActive: true, Pending: false, IsEndless: true,
  ServerTime: '2026-09-22T00:00:00Z', LastFrameAt: '2026-09-22T00:00:00Z',
  Activity: '플레이 중', Source: '캡처보드', EndlessClears: 51, EndlessLives: 6, EndlessClearsKnown: true,
  Error: '', ClearOcrError: '',
  Course: { Title: '테스트 맵', Code: 'ABC-123-XYZ', Creator: 'maker', Mode: '어마챌', Attempt: 2, Deaths: 3, Lives: 6, ElapsedSeconds: 90 }
});
async function harness(key, search = '') {
  const nodes = Object.fromEntries(['root', 'label', 'value', 'demo'].map(id => [id, { dataset: {}, style: {}, textContent: '', hidden: false }]));
  const span = () => ({textContent:'', appendChild(child){this.textContent+=child.textContent;}});
  nodes.value.appendChild=span().appendChild;
  let now = 0, data = base(), failure = false, count = 0;
  const timers = new Map(); let nextTimer = 0;
  const context = vm.createContext({
    window: { addEventListener: () => {} }, innerWidth: 800, innerHeight: 400,
    document: { createElement: span, getElementById: id => nodes[id], documentElement: { dataset: {} }, body: { dataset: {} } },
    location: { pathname: '/' + key + '.html', search },
    URLSearchParams, AbortController,
    performance: { now: () => now },
    setTimeout: (callback, delay) => { timers.set(++nextTimer, { callback, delay }); return nextTimer; },
    clearTimeout: id => timers.delete(id), setInterval: () => {},
    fetch: async () => { count++; if (failure) throw new Error('offline'); return { ok: true, json: async () => data }; }
  });
  // An older CEF runtime must still initialize and start polling.
  vm.runInContext('Object.hasOwn = undefined;', context);
  vm.runInContext(source, context);
  await new Promise(resolve => setImmediate(resolve));
  return { nodes, context, timers, count: () => count,
    setData: next => { data = next; }, fail: next => { failure = next; },
    advance: milliseconds => { now += milliseconds; vm.runInContext('tick()', context); },
    poll: () => vm.runInContext('poll()', context) };
}
async function main() {
  const expected = {
    'course-time': '00:01:30', 'course-code': 'ABC-123-XYZ', 'course-clears': '51클',
    'course-deaths': 3, 'course-title': '테스트 맵', 'course-creator': 'maker',
    'course-status': '플레이 중', 'course-mode': '어마챌', 'course-attempt': '2회차',
    'course-lives': 6, 'course-note': '', 'course-source': '캡처보드'
  };
  for (const [key, value] of Object.entries(expected)) {
    const h = await harness(key);
    assert.equal(String(h.nodes.value.textContent), String(value), key);
    assert.equal(h.count(), 1);
    assert.equal(h.nodes.demo.hidden, true);
    checks[key + ':liveWithoutObjectHasOwn'] = true;
  }
  const en = { ...base(), DisplayLanguage: 'en', Activity: 'Playing' };
  const localized = { ...expected, 'course-clears': '51 clears', 'course-status': 'Playing',
    'course-mode': 'Endless', 'course-attempt': 'Run 2' };
  for (const [key, value] of Object.entries(localized)) {
    const h = await harness(key);
    h.setData(en);
    await h.poll();
    assert.equal(String(h.nodes.value.textContent), String(value), key);
    h.setData(base());
    await h.poll();
    assert.equal(String(h.nodes.value.textContent), String(expected[key]), key);
    checks[key + ':languageSwitch'] = true;
  }
  const single = await harness('course-clears');
  single.setData({ ...en, EndlessClears: 1 });
  await single.poll();
  assert.equal(single.nodes.value.textContent, '1 clear');
  checks.singularClear = true;

  const longRun = await harness('course-time');
  const longState = base();
  longState.Course.ElapsedSeconds = 90061;
  longRun.setData(longState);
  await longRun.poll();
  assert.equal(longRun.nodes.value.textContent, '25:01:01');
  checks.elapsedTimeKeepsWholeDays = true;

  const creator = await harness('course-creator');
  const noName = base();
  noName.Course.Creator = '';
  creator.setData(noName);
  await creator.poll();
  assert.equal(creator.nodes.value.textContent, '제작자 미확인');
  checks.unreadableCreatorHasConsistentLabel = true;

  const timer = await harness('course-time');
  timer.advance(1100);
  assert.equal(timer.nodes.value.textContent, '00:01:31');
  checks.freshTimerInterpolates = true;
  const slowCapture = await harness('course-time'); const slowState = base(); slowState.IntervalMs=10000;
  slowCapture.setData(slowState); await slowCapture.poll(); slowCapture.advance(5000);
  assert.equal(slowCapture.nodes.value.textContent,'00:01:35');
  assert.equal(slowCapture.nodes.root.dataset.connection,'live');
  checks.slowCaptureIntervalDoesNotCauseFalseDisconnect=true;
  const stale = base(); stale.LastFrameAt = '2026-09-21T23:59:00Z'; stale.Course.ElapsedSeconds = 150;
  timer.setData(stale); await timer.poll();
  assert.equal(timer.nodes.value.textContent, '00:02:30');
  timer.advance(9000);
  assert.equal(timer.nodes.value.textContent, '00:02:30');
  checks.staleFrameAcceptsServerTimeWithoutExtrapolation = true;
  const stopped = base(); stopped.Tracking = false; stopped.IsRunning = false; stopped.Course.ElapsedSeconds = 162;
  timer.setData(stopped); await timer.poll(); timer.advance(2000);
  assert.equal(timer.nodes.value.textContent, '00:02:42');
  checks.stoppedTimerUsesFinalTime = true;
  timer.fail(true); await timer.poll(); timer.advance(4000);
  assert.equal(timer.nodes.value.textContent, '00:02:42');
  timer.fail(false); timer.setData(base()); await timer.poll();
  assert.equal(timer.nodes.value.textContent, '00:01:30');
  checks.disconnectFreezesAndReconnectRecovers = true;
  const pending = base(); pending.Pending = true; timer.setData(pending); await timer.poll();
  assert.equal(timer.nodes.root.dataset.visible, 'true');
  checks.pendingKeepsCurrentMapVisibleUntilCodeCompared = true;
  for (const key of ['course-time','course-code','course-deaths','course-title','course-creator']) {
    const h = await harness(key);
    assert.equal(h.nodes.root.dataset.visible, 'true');
    const previousText = h.nodes.value.textContent;
    for (const reason of ['코스 나감','코스 클리어!']) {
      const ended = base(); ended.IsCourseActive = false; ended.IsRunning = false; ended.Activity = reason;
      ended.Course.Title = '퇴장 중 이 텍스트로 바뀌면 안 됨'; ended.Course.ElapsedSeconds = 999;
      h.setData(ended); await h.poll(); h.advance(2000);
      assert.equal(h.nodes.root.dataset.visible, 'false');
      assert.equal(h.nodes.root.hidden, false, 'exit must animate instead of display:none');
      assert.equal(h.nodes.value.textContent, previousText, 'keep outgoing text while sliding');
      h.setData(base()); await h.poll();
      assert.equal(h.nodes.root.dataset.visible, 'true');
    }
    for (const direction of ['left','right','up','down']) {
      const configured = base(); configured.OverlayDirections = { [key]: direction, 'unrelated': 'down' };
      h.setData(configured); await h.poll();
      assert.equal(h.nodes.root.dataset.direction, direction);
    }
    const noCourse = base(); noCourse.Course = null;
    h.setData(noCourse); await h.poll(); assert.equal(h.nodes.root.dataset.visible, 'false');
    checks[key + ':exitClearReentryAndFourDirections'] = true;
  }
  const inactiveStatus = await harness('course-status'); const exited = base(); exited.IsCourseActive = false; exited.Activity = '코스 나감';
  inactiveStatus.setData(exited); await inactiveStatus.poll();
  assert.equal(inactiveStatus.nodes.root.dataset.visible, 'true');
  assert.equal(inactiveStatus.nodes.value.textContent, '코스 나감');
  checks.statusRemainsVisibleAfterExit = true;
  const title = await harness('course-title');
  const unlabeled = base();
  unlabeled.Course.Title = '';
  unlabeled.Course.DisplayTitle = '';
  title.setData(unlabeled);
  await title.poll();
  assert.equal(title.nodes.value.textContent, '제목 미확인');
  checks.activeMapWithoutTextEngineIsNotWaitingForStart = true;

  for (const [layer, field, missing] of [[title, 'Title', '제목 미확인'], [creator, 'Creator', '제작자 미확인']]) {
    const loading = base();
    layer.setData(loading);
    await layer.poll();
    const name = loading.Course[field];
    loading.Course.NamesPending = true;
    loading.Course[field] = '';
    await layer.poll();
    assert.equal(layer.nodes.value.textContent, '');
    assert.equal(layer.nodes.root.dataset.visible, 'false');
    loading.Course[field] = name;
    await layer.poll();
    assert.equal(layer.nodes.value.textContent, name);
    assert.equal(layer.nodes.root.dataset.visible, 'true');
    loading.Course[field] = '';
    await layer.poll();
    assert.equal(layer.nodes.root.dataset.visible, 'false');
    loading.Course.NamesPending = false;
    await layer.poll();
    assert.equal(layer.nodes.value.textContent, missing);
    assert.equal(layer.nodes.root.dataset.visible, 'true');
    checks[field + 'BlankOnlyWhilePending'] = true;
  }

  const code = await harness('course-code'); const changed = base(); changed.Course.Code = 'DEF-456-HJK';
  code.setData(changed); await code.poll();
  assert.equal(code.nodes.value.textContent, 'DEF-456-HJK');
  checks.laterApiResponseUpdatesIndividualValue = true;
  for (const key of ['course-clears', 'course-lives']) {
    const h = await harness(key); const normal = base(); normal.IsEndless = false;
    h.setData(normal); await h.poll(); assert.equal(h.nodes.root.hidden, true);
    h.setData(base()); await h.poll(); assert.equal(h.nodes.root.hidden, false);
  }
  checks.endlessOnlyFieldsHideAndRestore = true;
  const note = await harness('course-note'); assert.equal(note.nodes.root.hidden, true);
  const error = base(); error.ClearOcrError = '숫자 확인 필요';
  note.setData(error); await note.poll();
  assert.equal(note.nodes.root.hidden, true);
  assert.equal(note.nodes.value.textContent, '');
  const confirmed = await harness('course-clears');
  for (const value of [508, 508, 509, 510]) {
    confirmed.setData({...error, EndlessClears:value, ClearOcrPending:true});
    await confirmed.poll();
    assert.equal(confirmed.nodes.value.textContent, value+'클');
  }
  checks.mapWarningsStayInManager = true;
  const connectionError = base(); connectionError.Error = '연결 확인 필요';
  note.setData(connectionError); await note.poll();
  assert.equal(note.nodes.root.hidden, false); assert.equal(note.nodes.value.textContent, '연결 확인 필요');
  checks.noteOnlyAppearsWhenRelevant = true;
  const demo = await harness('course-time', '?demo=1');
  assert.equal(demo.count(), 0); assert.equal(demo.nodes.demo.hidden, false);
  demo.advance(6000); assert.equal(demo.nodes.value.textContent, '00:12:34');
  checks.demoIsExplicitStaticAndNeverPolls = true;
  const status = await harness('course-status'); status.fail(true); await status.poll();
  assert.equal(status.nodes.value.textContent, '서버 연결 확인');
  assert.ok([...status.timers.values()].some(t => t.delay === 500));
  checks.failedRequestShowsStatusAndSchedulesRetry = true;
  const timeout = await harness('course-status');
  timeout.context.fetch = (url, options) => new Promise((resolve, reject) => options.signal.addEventListener('abort', () => reject(new Error('timeout'))));
  const request = timeout.poll();
  const pendingTimeout = [...timeout.timers.values()].find(t => t.delay === 2500);
  assert.ok(pendingTimeout); pendingTimeout.callback(); await request;
  assert.equal(timeout.nodes.value.textContent, '서버 연결 확인');
  assert.ok([...timeout.timers.values()].some(t => t.delay === 500));
  checks.hungRequestAbortsAndRetries = true;
  const report = { verifiedAt: new Date().toISOString(), checks, errors: [] };
  if (process.argv[2]) {
    fs.mkdirSync(path.dirname(path.resolve(process.argv[2])), { recursive: true });
    fs.writeFileSync(process.argv[2], JSON.stringify(report, null, 2));
  }
  console.log(JSON.stringify(report));
}
main().catch(error => { console.error(error); process.exitCode = 1; });
