/* 枢机 QuantPivot Android — 数据抓取、行情解析、评分卡与 v3 操作单规则内核
 * 所有计算在手机本机完成；不依赖桌面端常驻，不自动下单。
 */
(function (global) {
  'use strict';

  const INDEX_SECIDS = '1.000001,0.399001,0.399006,1.000300,1.000688,0.899050';
  const BOARD_SECIDS = '90.BK0457,90.BK1027,90.BK1287,90.BK1015,90.BK0732,90.BK1036,90.BK0459,90.BK1037,90.BK1038,90.BK1019,90.BK0538,90.BK0471,90.BK1237,90.BK0737,90.BK0448';
  const EM_ULIST = 'https://push2.eastmoney.com/api/qt/ulist.np/get?fltt=2&invt=2&fields=f2,f3,f4,f6,f12,f14,f104,f105,f106,f62&secids=';
  const EM_KLINE = 'https://push2his.eastmoney.com/api/qt/stock/kline/get?klt=101&fqt=1&lmt=';
  const EM_KLINE_TAIL = '&end=20500101&fields1=f1,f2,f3,f4,f5,f6&fields2=f51,f52,f53,f54,f55,f56,f57,f58,f59,f60,f61&secid=';
  const EM_POOL = 'https://push2ex.eastmoney.com/getTopic';
  const POOL_QUERY = '?ut=7eea3edcaed734bea9cbfc24409ed989&dpt=wz.ztzt&Pageindex=0&pagesize=1&sort=';

  // ---------------- small utils ----------------
  function num(v) {
    if (v === null || v === undefined || v === '' || v === '-') return NaN;
    const n = Number(v);
    return Number.isFinite(n) ? n : NaN;
  }
  function finite(v) { return typeof v === 'number' && Number.isFinite(v); }
  function meanFinite() {
    let sum = 0, n = 0;
    for (let i = 0; i < arguments.length; i++) {
      const v = arguments[i];
      if (finite(v)) { sum += v; n++; }
    }
    return n ? sum / n : NaN;
  }
  function round2(v) { return Math.round((v + Number.EPSILON) * 100) / 100; }
  function round4(v) { return Math.round((v + Number.EPSILON) * 10000) / 10000; }
  function tradeConfirmed(t) {
    if (!t) return false;
    const st = String(t.status || 'confirmed').trim().toLowerCase();
    return st === 'confirmed';
  }
  function esc(s) {
    return String(s == null ? '' : s)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  }
  function fmtFixed(v, d) {
    if (!finite(v)) return '—';
    const neg = v < 0;
    const s = Math.abs(v).toFixed(d == null ? 2 : d);
    const parts = s.split('.');
    parts[0] = parts[0].replace(/\B(?=(\d{3})+(?!\d))/g, ',');
    return (neg ? '-' : '') + parts[0] + (parts.length > 1 ? '.' + parts[1] : '');
  }
  function fmtMoney(v) {
    if (!finite(v)) return '—';
    return (v < 0 ? '-¥' : '¥') + fmtFixed(Math.abs(v), 2);
  }
  function fmtSignedMoney(v) {
    if (!finite(v)) return '—';
    if (Math.abs(v) < 0.005) return '¥0.00';
    return (v > 0 ? '+¥' : '-¥') + fmtFixed(Math.abs(v), 2);
  }
  function fmtPct(v, digits) {
    if (!finite(v)) return '—';
    const d = digits == null ? 2 : digits;
    if (Math.abs(v) < 0.005) return (0).toFixed(d) + '%';
    return (v > 0 ? '+' : '-') + Math.abs(v).toFixed(d) + '%';
  }
  function fmtInt(v) { return finite(v) ? String(Math.round(v)) : '—'; }
  function fmtAmountYi(v) {
    if (!finite(v)) return '—';
    if (Math.abs(v) >= 10000) return (v / 10000).toFixed(2) + ' 万亿';
    if (Math.abs(v) >= 1000) return v.toFixed(0) + ' 亿';
    return v.toFixed(1) + ' 亿';
  }
  function fmtPrice(v, digits) {
    if (!finite(v)) return '—';
    const d = digits == null ? (Math.abs(v) < 10 ? 4 : 2) : digits;
    return fmtFixed(v, d);
  }
  function clsOf(v) { return finite(v) && v > 0.00001 ? 'up' : (finite(v) && v < -0.00001 ? 'down' : 'flat'); }
  function pad2(n) { return (n < 10 ? '0' : '') + n; }
  function dateStr(d) {
    return d.getFullYear() + '-' + pad2(d.getMonth() + 1) + '-' + pad2(d.getDate());
  }
  // 行情状态按北京时间（UTC+8）判断，不受设备时区影响；返回的 Date 本地字段即北京时间。
  function beijingNow(ts) {
    const raw = ts == null ? Date.now() : (ts instanceof Date ? ts.getTime() : Number(ts));
    const t = Number.isFinite(raw) ? raw : Date.now();
    return new Date(t + 8 * 3600000 + new Date(t).getTimezoneOffset() * 60000);
  }
  function beijingDateStr(ts) {
    const raw = ts == null ? Date.now() : (ts instanceof Date ? ts.getTime() : Number(ts));
    const t = Number.isFinite(raw) ? raw : Date.now();
    const b = new Date(t + 8 * 3600000);
    return b.getUTCFullYear() + '-' + pad2(b.getUTCMonth() + 1) + '-' + pad2(b.getUTCDate());
  }
  function timeStr(d) { return pad2(d.getHours()) + ':' + pad2(d.getMinutes()) + ':' + pad2(d.getSeconds()); }
  function dateTimeStr(d) { return dateStr(d) + ' ' + timeStr(d); }
  function parseYmdHms(raw) {
    const m = /^(\d{4})(\d{2})(\d{2})(\d{2})(\d{2})(\d{2})$/.exec(String(raw || '').trim());
    return m ? (m[1] + '-' + m[2] + '-' + m[3] + ' ' + m[4] + ':' + m[5] + ':' + m[6]) : String(raw || '');
  }
  function parseDateOnly(s) {
    const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(String(s || ''));
    if (!m) return null;
    const d = new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3]));
    return isNaN(d.getTime()) ? null : d;
  }
  function minutesOfDay(now) { return now.getHours() * 60 + now.getMinutes() + now.getSeconds() / 60; }
  function isWeekday(d) { const w = d.getDay(); return w !== 0 && w !== 6; }
  // 沪深交易所 2025-2027 年休市安排（含周末调休休市；来源：上交所历年休市通知）
  const CLOSED_RANGES = [
    ['2025-01-01', '2025-01-01'], ['2025-01-28', '2025-02-04'], ['2025-04-04', '2025-04-06'], ['2025-05-01', '2025-05-05'], ['2025-05-31', '2025-06-02'], ['2025-10-01', '2025-10-08'],
    ['2026-01-01', '2026-01-03'], ['2026-02-15', '2026-02-23'], ['2026-04-04', '2026-04-06'], ['2026-05-01', '2026-05-05'], ['2026-06-19', '2026-06-21'], ['2026-09-25', '2026-09-27'], ['2026-10-01', '2026-10-07'],
    ['2027-01-01', '2027-01-03'], ['2027-02-05', '2027-02-13'], ['2027-04-03', '2027-04-05'], ['2027-05-01', '2027-05-05'], ['2027-06-09', '2027-06-09'], ['2027-09-15', '2027-09-15'], ['2027-10-01', '2027-10-07']
  ];
  const CLOSED_SET = (function () {
    const set = {};
    CLOSED_RANGES.forEach(function (r) {
      const a = parseDateOnly(r[0]), b = parseDateOnly(r[1]);
      if (!a || !b) return;
      for (let d = new Date(a.getTime()); d <= b; d.setDate(d.getDate() + 1)) set[dateStr(d)] = true;
    });
    return set;
  })();
  // 内置休市表覆盖 2025-2027；未公布年份按工作日估算并明确提示，用户可追加自定义休市日。
  let EXTRA_HOLIDAYS = {};
  let DATA_CALENDAR_YEARS = {};
  function setExtraHolidays(list) {
    EXTRA_HOLIDAYS = {};
    DATA_CALENDAR_YEARS = {};
    (Array.isArray(list) ? list : []).forEach(function (x) {
      const d = String(x || '').trim();
      if (/^\d{4}-\d{2}-\d{2}$/.test(d)) EXTRA_HOLIDAYS[d] = true;
      if (/^\d{4}$/.test(d)) DATA_CALENDAR_YEARS[d] = true;
    });
  }
  function isHoliday(d) { const k = dateStr(d); return !!CLOSED_SET[k] || !!EXTRA_HOLIDAYS[k]; }
  function isTradingDay(d) { return !!d && isWeekday(d) && !isHoliday(d); }
  function calendarConfirmed(d) {
    const y = d.getFullYear();
    if (y >= 2025 && y <= 2027) return true;
    return !!DATA_CALENDAR_YEARS[String(y)];
  }
  function calendarNote(d) {
    return calendarConfirmed(d) ? '内置 2025–2027 休市表 + 自定义休市日' : (d.getFullYear() + ' 年休市安排未公布：按工作日估算，可添加自定义休市日');
  }
  function addTradingDays(d, n) {
    let cur = new Date(d.getFullYear(), d.getMonth(), d.getDate());
    if (!n) return cur;
    const step = n > 0 ? 1 : -1; let left = Math.abs(n);
    while (left > 0) { cur.setDate(cur.getDate() + step); if (isTradingDay(cur)) left--; }
    return cur;
  }
  function nextTradingDay(d) {
    let cur = new Date(d.getFullYear(), d.getMonth(), d.getDate());
    let guard = 0;
    while (!isTradingDay(cur) && guard++ < 366) cur.setDate(cur.getDate() + 1);
    return cur;
  }
  function countTradingDays(from, to) {
    const a = new Date(from.getFullYear(), from.getMonth(), from.getDate());
    const b = new Date(to.getFullYear(), to.getMonth(), to.getDate());
    if (b <= a) return 0;
    let cnt = 0;
    for (let d = new Date(a.getTime()); d.setDate(d.getDate() + 1), d <= b;) if (isTradingDay(d)) cnt++;
    return cnt;
  }
  function elapsedTradingMinutes(now) {
    const m = minutesOfDay(now);
    if (m < 9 * 60 + 30) return 0;
    if (m <= 11 * 60 + 30) return Math.max(0, Math.floor(m - (9 * 60 + 30)));
    if (m < 13 * 60) return 120;
    if (m <= 15 * 60) return 120 + Math.max(0, Math.floor(m - 13 * 60));
    return 240;
  }
  function phaseOf(now) {
    if (!isTradingDay(now)) return '休市';
    const m = minutesOfDay(now);
    if (m < 9 * 60 + 15) return '未开盘';
    if (m < 9 * 60 + 30) return '集合竞价';
    if (m < 11 * 60 + 30) return '交易中';
    if (m < 13 * 60) return '午间休市';
    if (m < 15 * 60) return '交易中';
    return '已收盘';
  }

  // ---------------- native / browser bridge ----------------
  const IS_NATIVE = !!(global.QpNative && typeof global.QpNative.fetchAsync === 'function');
  let seq = 0;
  const pending = new Map();
  global.__nativeFetch = function (id, ok, status, body, err) {
    const p = pending.get(id);
    if (!p) return;
    pending.delete(id);
    clearTimeout(p.timer);
    p.resolve({ ok: !!ok, status: status || 0, body: body || '', err: err || '' });
  };
  function makeBrowserBridge() {
    return {
      fetchAsync: function (id, url, headersJson, charset) {
        let h = '';
        try { h = btoa(unescape(encodeURIComponent(headersJson || '{}'))); } catch (e) { h = ''; }
        fetch('/__proxy?url=' + encodeURIComponent(url) + '&charset=' + encodeURIComponent(charset || 'UTF-8'), {
          headers: { 'X-QP-Headers': h }
        }).then(function (r) {
          return r.text().then(function (text) {
            global.__nativeFetch(id, r.ok, r.status, text, r.ok ? '' : 'HTTP ' + r.status);
          });
        }).catch(function (e) {
          global.__nativeFetch(id, false, 0, '', String(e));
        });
      },
      loadData: function (name) {
        try { return localStorage.getItem('qp_file_' + name) || ''; } catch (e) { return ''; }
      },
      saveData: function (name, content) {
        try { localStorage.setItem('qp_file_' + name, content == null ? '' : content); return true; } catch (e) { return false; }
      },
      readAsset: function () { return ''; },
      exportBackup: function (filename, content) {
        try {
          const blob = new Blob([content], { type: 'application/json' });
          const a = document.createElement('a');
          a.href = URL.createObjectURL(blob);
          a.download = filename || 'QuantPivot-backup.json';
          document.body.appendChild(a); a.click(); a.remove();
          setTimeout(function () { global.__nativeExportResult && global.__nativeExportResult(true, '已导出备份'); }, 50);
        } catch (e) {
          global.__nativeExportResult && global.__nativeExportResult(false, '导出失败');
        }
      },
      importBackup: function () {
        try {
          const inp = document.createElement('input');
          inp.type = 'file'; inp.accept = '.json,application/json,text/plain';
          inp.onchange = function () {
            const f = inp.files && inp.files[0];
            if (!f) { global.__nativeImportResult && global.__nativeImportResult(false, '已取消导入'); return; }
            const reader = new FileReader();
            reader.onload = function () { global.__nativeImportResult && global.__nativeImportResult(true, String(reader.result || '')); };
            reader.onerror = function () { global.__nativeImportResult && global.__nativeImportResult(false, '读取失败'); };
            reader.readAsText(f, 'utf-8');
          };
          inp.click();
        } catch (e) {
          global.__nativeImportResult && global.__nativeImportResult(false, '无法打开文件选择器');
        }
      },
      copyText: function (text) {
        if (navigator.clipboard && navigator.clipboard.writeText) {
          navigator.clipboard.writeText(text).then(function () { global.__nativeCopyResult && global.__nativeCopyResult(true); })
            .catch(function () { global.__nativeCopyResult && global.__nativeCopyResult(false); });
        } else {
          global.__nativeCopyResult && global.__nativeCopyResult(false);
        }
      },
      setThemeChrome: function () { },
      getDeviceInfo: function () {
        return JSON.stringify({ versionName: '0.1.0', versionCode: 1, model: 'Browser Preview', android: 'Preview', sdkInt: 0 });
      },
      getSecretStatus: function () {
        try { return JSON.stringify({ ths: !!localStorage.getItem('qp_sec_ths'), tushare: !!localStorage.getItem('qp_sec_tushare') }); }
        catch (e) { return JSON.stringify({ ths: false, tushare: false }); }
      },
      saveSecret: function (name, value) {
        try {
          if (!value) localStorage.removeItem('qp_sec_' + name); else localStorage.setItem('qp_sec_' + name, 'saved');
          return true;
        } catch (e) { return false; }
      },
      getSecret: function () { return ''; }
    };
  }
  const Bridge = IS_NATIVE ? global.QpNative : makeBrowserBridge();
  function getBridge() { return Bridge; }

  function nativeFetch(url, opts) {
    opts = opts || {};
    const charset = opts.charset || 'UTF-8';
    const headers = opts.headers || {};
    return new Promise(function (resolve) {
      const id = 'q' + (++seq);
      const timer = setTimeout(function () {
        if (pending.has(id)) {
          pending.delete(id);
          resolve({ ok: false, status: 0, body: '', err: '请求超时' });
        }
      }, opts.timeout || 16000);
      pending.set(id, { resolve: resolve, timer: timer });
      try {
        Bridge.fetchAsync(id, url, JSON.stringify(headers), charset);
      } catch (e) {
        pending.delete(id); clearTimeout(timer);
        resolve({ ok: false, status: 0, body: '', err: String(e) });
      }
    });
  }

  // ---------------- quote parsing ----------------
  function parseTencentMap(text) {
    const map = {};
    if (!text) return map;
    const re = /v_([A-Za-z0-9_.]+)="([^"]*)"/g;
    let m;
    while ((m = re.exec(text)) !== null) map[m[1]] = m[2];
    return map;
  }
  function parseTencentLine(symbol, body) {
    if (!body) return null;
    const f = body.split('~');
    if (symbol.indexOf('jj') === 0) {
      if (f.length < 9) return null;
      const nav = num(f[5]), pct = num(f[7]);
      const prev = finite(nav) && finite(pct) && pct !== -100 ? nav / (1 + pct / 100) : NaN;
      return {
        ok: true, symbol: symbol, market: 'jj', code: symbol.slice(2), name: (f[1] || '').trim(),
        price: nav, nav: nav, pct: pct, change: finite(nav) && finite(prev) ? nav - prev : NaN,
        prevClose: prev, open: NaN, high: NaN, low: NaN, amount: NaN,
        dateText: (f[8] || '').trim(), timeText: (f[8] || '').trim(), statusText: '最新净值',
        source: '腾讯基金', isFund: true, kind: 'fund', navDate: (f[8] || '').trim()
      };
    }
    if (f.length < 35) return null;
    const price = num(f[3]), prev = num(f[4]), open = num(f[5]);
    let change = num(f[31]), pct = num(f[32]);
    if (!finite(change) && finite(price) && finite(prev)) change = price - prev;
    if (!finite(pct) && finite(price) && finite(prev) && prev > 0) pct = (price / prev - 1) * 100;
    if (symbol.indexOf('us') === 0) {
      const rawTime = (f[30] || '').trim();
      const code = symbol.slice(2).replace(/^\./, '').toUpperCase();
      return {
        ok: true, symbol: symbol, market: 'us', code: code, name: (f[1] || '').trim(),
        price: finite(price) && price > 0 ? price : prev, pct: pct, change: change,
        prevClose: prev, open: open, high: num(f[33]), low: num(f[34]), amount: NaN,
        dateText: rawTime.slice(0, 10), timeText: rawTime, statusText: '美东时间',
        source: '腾讯美股', isFund: false, kind: /NDX|SPX|INX|DJI/.test(code) ? 'index' : 'stock'
      };
    }
    const rawTime = (f[30] || '').trim();
    const pretty = parseYmdHms(rawTime);
    const dText = pretty.length >= 10 ? pretty.slice(0, 10) : '';
    const today = beijingDateStr();
    const amtWan = num(f[37]);
    return {
      ok: true, symbol: symbol, market: symbol.slice(0, 2), code: (f[2] || symbol.slice(2)).trim(),
      name: (f[1] || '').trim(), price: finite(price) && price > 0 ? price : prev, pct: pct, change: change,
      prevClose: prev, open: open, high: num(f[33]), low: num(f[34]),
      amount: finite(amtWan) ? amtWan * 10000 : NaN,
      dateText: dText, timeText: pretty, statusText: dText && dText < today ? '截至收盘' : '行情时间',
      source: '腾讯行情', isFund: false, kind: 'stock'
    };
  }
  function tencentSymbol(market, code) {
    market = String(market || '').toLowerCase();
    code = String(code || '').trim().toUpperCase();
    if (market === 'jj') return 'jj' + code;
    if (market === 'us') {
      if (code === 'DJI') return 'us.DJI';
      if (code === 'SPX' || code === 'INX') return 'usINX';
      return 'us' + code;
    }
    return market + code;
  }
  function parseSinaQuoteText(text, market, code) {
    const symbol = String(market || '') + String(code || '');
    const m = new RegExp('hq_str_' + symbol.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + '="([^"]*)"').exec(text || '');
    if (!m) return null;
    const p = m[1].split(',');
    if (p.length < 32) return null;
    const price = num(p[3]), prev = num(p[2]), open = num(p[1]);
    if (!finite(price) || price <= 0) return null;
    const change = finite(prev) ? price - prev : NaN;
    const pct = finite(prev) && prev > 0 ? (price / prev - 1) * 100 : NaN;
    const dText = (p[30] || '').trim();
    return {
      ok: true, symbol: symbol, market: market, code: code, name: (p[0] || '').trim(),
      price: price, pct: pct, change: change, prevClose: prev, open: open,
      high: num(p[4]), low: num(p[5]), amount: num(p[9]),
      dateText: dText, timeText: dText + ' ' + (p[31] || '').trim(),
      statusText: dText && dText < beijingDateStr() ? '截至收盘' : '行情时间',
      source: '新浪行情', isFund: false, kind: 'stock'
    };
  }

  // ---------------- search ----------------
  function normalizeUsCode(raw) {
    let s = String(raw || '').trim().toLowerCase();
    if (s.charAt(0) === '.') s = s.slice(1);
    const dot = s.indexOf('.');
    if (dot > 0) s = s.slice(0, dot);
    const up = s.toUpperCase();
    return up === 'INX' ? 'SPX' : up;
  }
  function decodeUnicodeEscapes(s) {
    return String(s || '').replace(/\\u([0-9a-fA-F]{4})/g, function (_, h) {
      try { return String.fromCharCode(parseInt(h, 16)); } catch (e) { return '\\u' + h; }
    });
  }
  function parseSmartbox(text, keyword, usOnly, existing, maxTotal) {
    const list = existing || [];
    const seen = new Set(list.map(function (x) { return x.market + '|' + x.code; }));
    const m = /v_hint="([^"]*)"/.exec(text || '');
    if (!m) return list;
    let body = m[1];
    if (!body || body === 'N') return list;
    body = decodeUnicodeEscapes(body);
    const parts = body.split('^');
    const kw = String(keyword || '').toLowerCase();
    for (let i = 0; i < parts.length; i++) {
      if (list.length >= maxTotal) break;
      const p = parts[i].split('~');
      if (p.length < 5) continue;
      const market = String(p[0] || '').trim().toLowerCase();
      const rawCode = String(p[1] || '').trim();
      const name = String(p[2] || '').trim();
      const rawType = String(p[4] || '').trim().toUpperCase();
      let code = rawCode, kind = null, label = '';
      if (market === 'us') {
        if (rawType === 'ZS') { kind = 'index'; label = '美股指数'; code = normalizeUsCode(rawCode); }
        else if (rawType === 'GP') {
          const lowName = name.toLowerCase();
          const leveraged = lowName.indexOf('etf') >= 0 || lowName.indexOf('期权收益') >= 0 || name.indexOf('做多') >= 0 || name.indexOf('做空') >= 0 || name.indexOf('倍做') >= 0;
          const wants = kw.indexOf('etf') >= 0 || kw.indexOf('基金') >= 0 || kw.indexOf('杠杆') >= 0 || kw.indexOf('做多') >= 0 || kw.indexOf('做空') >= 0 || kw.indexOf('倍') >= 0 || kw.indexOf('期权') >= 0;
          if (leveraged && !wants) continue;
          kind = 'stock'; label = '美股'; code = normalizeUsCode(rawCode);
        }
      } else if (!usOnly) {
        if (market === 'jj') { kind = 'fund'; label = rawType === 'QDII' ? 'QDII 基金' : '场外基金'; }
        else if (market === 'sh' || market === 'sz' || market === 'bj') {
          if (rawType === 'GP-A') { kind = 'stock'; label = market === 'bj' ? '北交所' : 'A股'; }
          else if (rawType === 'ETF') { kind = 'etf'; label = 'ETF'; }
          else if (rawType === 'LOF') { kind = 'etf'; label = 'LOF'; }
          else if (rawType === 'ZS') { kind = 'index'; label = '指数'; }
        }
      }
      if (!kind || !code) continue;
      const key = market + '|' + code;
      if (seen.has(key)) continue;
      seen.add(key);
      list.push({ code: code, name: name, market: market, kind: kind, typeLabel: label });
    }
    return list;
  }
  async function searchMarket(keyword) {
    const q = String(keyword || '').trim();
    if (!q) return [];
    let list = [];
    const headers = { Referer: 'https://gu.qq.com/' };
    try {
      const rUs = await nativeFetch('https://smartbox.gtimg.cn/s3/?q=' + encodeURIComponent(q) + '&t=us', { headers: headers, charset: 'UTF-8', timeout: 9000 });
      if (rUs.ok) list = parseSmartbox(decodeUnicodeEscapes(rUs.body), q, true, list, 8);
    } catch (e) { /* ignore */ }
    try {
      const rAll = await nativeFetch('https://smartbox.gtimg.cn/s3/?q=' + encodeURIComponent(q) + '&t=all', { headers: headers, charset: 'UTF-8', timeout: 9000 });
      if (rAll.ok) list = parseSmartbox(decodeUnicodeEscapes(rAll.body), q, false, list, 20);
    } catch (e) { /* ignore */ }
    if (list.length) return list;
    try {
      const r = await nativeFetch('https://searchapi.eastmoney.com/api/suggest/get?input=' + encodeURIComponent(q) + '&type=14&token=D43BF722C8E33BDC906FB84D85E326E8', { headers: { Referer: 'https://quote.eastmoney.com/' }, charset: 'UTF-8', timeout: 9000 });
      if (!r.ok) return [];
      const j = JSON.parse(r.body);
      const arr = (((j || {}).QuotationCodeTable || {}).Data) || [];
      for (let i = 0; i < arr.length && list.length < 20; i++) {
        const d = arr[i]; const code = String(d.Code || ''); const name = String(d.Name || ''); const qid = String(d.QuoteID || ''); const st = String(d.SecurityTypeName || '');
        if (code.length !== 6 || qid.length < 8) continue;
        const market = qid.indexOf('1.') === 0 ? 'sh' : (qid.indexOf('0.') === 0 ? 'sz' : '');
        if (!market) continue;
        let kind = 'stock', label = 'A股';
        if (st.toUpperCase().indexOf('ETF') >= 0) { kind = 'etf'; label = 'ETF'; }
        else if (st.indexOf('指数') >= 0) { kind = 'index'; label = '指数'; }
        const key = market + '|' + code;
        if (list.some(function (x) { return x.market === market && x.code === code; })) continue;
        list.push({ code: code, name: name, market: market, kind: kind, typeLabel: label });
      }
    } catch (e) { /* ignore */ }
    return list;
  }

  // ---------------- quote detail ----------------
  async function fetchQuoteDetail(item) {
    const market = item.market;
    const code = item.code;
    if (market === 'jj') {
      const sym = 'jj' + code;
      const r = await nativeFetch('https://qt.gtimg.cn/q=' + sym, { headers: { Referer: 'https://gu.qq.com/' }, charset: 'GBK' });
      if (r.ok) {
        const map = parseTencentMap(r.body);
        const q = parseTencentLine(sym, map[sym]);
        if (q && q.ok) return q;
      }
      return { ok: false, error: '未获取到基金净值' };
    }
    const sym = tencentSymbol(market, code);
    const r = await nativeFetch('https://qt.gtimg.cn/q=' + sym, { headers: { Referer: 'https://gu.qq.com/' }, charset: 'GBK' });
    if (r.ok) {
      const map = parseTencentMap(r.body);
      const q = parseTencentLine(sym, map[sym]);
      if (q && q.ok) {
        if (!q.kind || q.kind === 'stock') q.kind = item.kind || q.kind;
        q.code = item.code || q.code;
        if (!q.name) q.name = item.name || '';
        return q;
      }
    }
    if (market === 'sh' || market === 'sz' || market === 'bj') {
      const r2 = await nativeFetch('https://hq.sinajs.cn/list=' + sym, { headers: { Referer: 'https://finance.sina.com.cn/' }, charset: 'GBK' });
      if (r2.ok) {
        const q2 = parseSinaQuoteText(r2.body, market, code);
        if (q2) { q2.kind = item.kind || q2.kind; return q2; }
      }
    }
    return { ok: false, error: '未获取到行情' };
  }

  // ---------------- K-lines & fallback ----------------
  async function fetchKlineEm(secid, count) {
    const lim = Math.max(40, Math.min(600, Math.round(num(count)) || 160));
    const r = await nativeFetch(EM_KLINE + lim + EM_KLINE_TAIL + secid, { headers: { Referer: 'https://quote.eastmoney.com/' }, charset: 'UTF-8', timeout: 12000 });
    if (!r.ok) throw new Error('HTTP ' + r.status);
    const j = JSON.parse(r.body);
    const kl = ((j || {}).data || {}).klines;
    if (!Array.isArray(kl) || !kl.length) throw new Error('K线为空');
    const bars = [];
    for (let i = 0; i < kl.length; i++) {
      const p = String(kl[i]).split(',');
      if (p.length < 7) continue;
      bars.push({ date: p[0], open: num(p[1]), close: num(p[2]), high: num(p[3]), low: num(p[4]), amount: num(p[6]) });
    }
    if (!bars.length) throw new Error('K线解析失败');
    return { bars: bars, source: 'em' };
  }
  async function fetchKlineSina(sym, count) {
    const lim = Math.max(40, Math.min(600, Math.round(num(count)) || 160));
    const url = 'https://money.finance.sina.com.cn/quotes_service/api/json_v2.php/CN_MarketData.getKLineData?symbol=' + sym + '&scale=240&ma=no&datalen=' + lim;
    const r = await nativeFetch(url, { headers: { Referer: 'https://finance.sina.com.cn/' }, charset: 'UTF-8', timeout: 12000 });
    if (!r.ok) throw new Error('HTTP ' + r.status);
    const arr = JSON.parse(r.body);
    if (!Array.isArray(arr) || !arr.length) throw new Error('新浪K线为空');
    const bars = arr.map(function (d) {
      return { date: String(d.day || ''), open: num(d.open), close: num(d.close), high: num(d.high), low: num(d.low), amount: NaN };
    }).filter(function (b) { return b.date.length >= 10 && finite(b.close); });
    if (!bars.length) throw new Error('新浪K线解析失败');
    return { bars: bars, source: 'sina' };
  }
  async function fetchKlineTencent(sym, count) {
    const lim = Math.max(40, Math.min(600, Math.round(num(count)) || 160));
    const url = 'https://proxy.finance.qq.com/ifzqgtimg/appstock/app/newfqkline/get?_var=kline_dayqfq&param=' + sym + ',day,,,' + lim + ',qfq';
    const r = await nativeFetch(url, { headers: { Referer: 'https://gu.qq.com/' }, charset: 'UTF-8', timeout: 12000 });
    if (!r.ok) throw new Error('HTTP ' + r.status);
    const text = r.body || '';
    const start = text.indexOf('{');
    if (start < 0) throw new Error('腾讯K线格式异常');
    const j = JSON.parse(text.slice(start));
    const d = ((j || {}).data || {})[sym];
    const arr = (d && (d.day || d.qfqday)) || [];
    if (!Array.isArray(arr) || !arr.length) throw new Error('腾讯K线为空');
    const bars = [];
    for (let i = 0; i < arr.length; i++) {
      const p = arr[i];
      if (!Array.isArray(p) || p.length < 5) continue;
      const date = String(p[0] || '').slice(0, 10);
      const close = num(p[2]);
      if (!date || !finite(close)) continue;
      // 腾讯 newfqkline：p[1]=开 p[2]=收 p[3]=高 p[4]=低 p[5]=量(手) p[8]=成交额(万元)
      const amtWan = p.length > 8 ? num(p[8]) : NaN;
      bars.push({
        date: date, open: num(p[1]), close: close, high: num(p[3]), low: num(p[4]),
        amount: finite(amtWan) ? amtWan * 10000 : NaN
      });
    }
    if (!bars.length) throw new Error('腾讯K线解析失败');
    return { bars: bars, source: 'tencent' };
  }
  async function fetchKline(secid, sinaSym, tencentSym, count) {
    // 腾讯 newfqkline 同时提供今日盘中日K与成交额(万元)，实测比东财 push2his 更稳定；东财/新浪依次兜底。
    try { return await fetchKlineTencent(tencentSym, count); } catch (e) {
      try { return await fetchKlineEm(secid, count); } catch (e1) {
        try { return await fetchKlineSina(sinaSym, count); } catch (e2) { return { bars: [], source: 'none', error: String(e2) }; }
      }
    }
  }
  function calculateKlineMetrics(shBars, szBars, hsBars, now, today) {
    const out = { tradeDate: '', prevLow: NaN, ma20: NaN, hsMa20: NaN, avg5Amount: NaN, klineSource: 'none' };
    if (!shBars || !shBars.length) return out;
    let refIdx = shBars.length - 1;
    if (shBars[refIdx].date === today && minutesOfDay(now) < 9 * 60 + 30 && refIdx >= 21) refIdx -= 1;
    if (refIdx < 0) return out;
    out.tradeDate = shBars[refIdx].date || '';
    out.prevLow = refIdx >= 1 ? shBars[refIdx - 1].low : NaN;
    if (refIdx >= 19) {
      let sum = 0, n = 0;
      for (let i = refIdx - 19; i <= refIdx; i++) { if (finite(shBars[i].close)) { sum += shBars[i].close; n++; } }
      out.ma20 = n === 20 ? sum / 20 : NaN;
    }
    if (hsBars && hsBars.length >= 20) {
      let hi = hsBars.length - 1;
      if (hsBars[hi].date === today && minutesOfDay(now) < 9 * 60 + 30 && hi >= 20) hi -= 1;
      if (hi >= 19) {
        let sum = 0, n = 0;
        for (let i = hi - 19; i <= hi; i++) { if (finite(hsBars[i].close)) { sum += hsBars[i].close; n++; } }
        out.hsMa20 = n === 20 ? sum / 20 : NaN;
      }
    }
    if (szBars && szBars.length >= 7 && shBars.length >= 7 && refIdx >= 6) {
      const szAmt = {};
      for (let i = 0; i < szBars.length; i++) if (finite(szBars[i].amount)) szAmt[szBars[i].date] = szBars[i].amount;
      let tot = 0, cnt = 0;
      for (let i = refIdx - 5; i <= refIdx - 1; i++) {
        if (i < 0) continue;
        const a = szAmt[shBars[i].date];
        if (finite(a) && finite(shBars[i].amount)) { tot += (shBars[i].amount + a) / 1e8; cnt++; }
      }
      if (cnt > 0) out.avg5Amount = tot / cnt;
    }
    return out;
  }

  // ---------------- market snapshot ----------------
  function parseNdxSina(text) {
    const m = /hq_str_gb_ndx="([^"]*)"/.exec(text || '');
    if (!m) return NaN;
    const p = m[1].split(',');
    return p.length > 2 ? num(p[2]) : NaN;
  }
  function parseBoardsFromSina(hyText, conText) {
    function parseDict(t) {
      const a = t.indexOf('{'), b = t.lastIndexOf('}');
      if (a < 0 || b <= a) return {};
      try { return JSON.parse(t.slice(a, b + 1)); } catch (e) { return {}; }
    }
    function toRows(dict) {
      const rows = [];
      Object.keys(dict).forEach(function (k) {
        const p = String(dict[k] || '').split(',');
        if (p.length < 6) return;
        const pct = num(p[5]);
        if (finite(pct)) rows.push({ name: p[1], pct: pct });
      });
      return rows;
    }
    const hy = toRows(parseDict(hyText));
    const con = toRows(parseDict(conText));
    function get(list, name) {
      for (let i = 0; i < list.length; i++) if (list[i].name === name) return list[i].pct;
      return NaN;
    }
    let grid = get(con, '智能电网'); if (!finite(grid)) grid = get(hy, '电力行业');
    const metal = get(hy, '有色金属');
    let gold = get(con, '黄金概念');
    let rare = get(con, '稀缺资源'); if (!finite(rare)) rare = metal;
    const elec = meanFinite(get(hy, '电子器件'), get(hy, '电子信息'));
    const chem = meanFinite(get(hy, '化工行业'), get(hy, '化纤行业'));
    const tech = meanFinite(get(hy, '电子信息'), get(hy, '电子器件'), get(con, '国产软件'));
    return { ok: finite(grid) || finite(metal) || finite(gold), grid: grid, metal: metal, gold: gold, rare: rare, elec: elec, chem: chem, tech: tech };
  }
  function parseTencentIndices(text) {
    const map = parseTencentMap(text);
    const defs = [
      ['sh000001', '000001', '上证指数'], ['sz399001', '399001', '深证成指'], ['sz399006', '399006', '创业板指'],
      ['sh000300', '000300', '沪深300'], ['sh000688', '000688', '科创50'], ['bj899050', '899050', '北证50']
    ];
    const list = [];
    for (let i = 0; i < defs.length; i++) {
      const d = defs[i];
      const body = map[d[0]];
      if (!body) continue;
      const f = body.split('~');
      if (f.length < 38) continue;
      const price = num(f[3]), pct = num(f[32]), amtWan = num(f[37]);
      if (!finite(price) || !finite(pct)) continue;
      list.push({ code: d[1], name: d[2], price: price, pct: pct, amount: finite(amtWan) ? amtWan / 10000 : NaN, up: NaN, down: NaN });
    }
    return list;
  }
  function parseSinaIndices(text) {
    const map = {};
    const re = /var hq_str_([A-Za-z0-9_]+)="([^"]*)";?/g; let m;
    while ((m = re.exec(text || '')) !== null) map[m[1]] = m[2];
    const defs = [
      ['s_sh000001', '000001', '上证指数'], ['s_sz399001', '399001', '深证成指'], ['s_sz399006', '399006', '创业板指'],
      ['s_sh000300', '000300', '沪深300'], ['s_sh000688', '000688', '科创50'], ['s_sj899050', '899050', '北证50']
    ];
    // 新浪北证代码是 s_bj899050
    defs[5][0] = 's_bj899050';
    const list = [];
    for (let i = 0; i < defs.length; i++) {
      const p = String(map[defs[i][0]] || '').split(',');
      if (p.length < 6) continue;
      const price = num(p[1]), pct = num(p[3]), amt = num(p[5]);
      if (!finite(price) || !finite(pct)) continue;
      list.push({
        code: defs[i][1], name: defs[i][2], price: price, pct: pct,
        amount: finite(amt) ? (defs[i][1] === '899050' ? amt / 1e8 : amt / 10000) : NaN,
        up: NaN, down: NaN
      });
    }
    return list;
  }
  function findFundMeta(data, code) {
    if (!data) return null;
    const hs = data.config && Array.isArray(data.config.holdings) ? data.config.holdings : [];
    for (let i = 0; i < hs.length; i++) if (hs[i] && hs[i].code === code) return hs[i];
    const fs = data.portfolio && Array.isArray(data.portfolio.funds) ? data.portfolio.funds : [];
    for (let i = 0; i < fs.length; i++) if (fs[i] && fs[i].code === code) return fs[i];
    return null;
  }
  function isQdii(h) {
    if (!h) return false;
    if (h.qdii === true || String(h.fundType || '').toLowerCase() === 'qdii') return true;
    const ft = String(h.fundType || '').trim();
    if (ft && ft !== 'other') return false;
    const all = [h.name, h.indexName, h.etfName, h.group].map(function (x) { return String(x || ''); }).join(' ');
    return /QDII/i.test(all) || /纳斯达克|纳指|标普|道琼斯|日经|德国|法国|欧洲|美国|全球|海外/i.test(all);
  }
  function confirmDaysOf(h) {
    const n = Math.round(num(h && h.confirmDays));
    if (finite(n) && n > 0) return n;
    return isQdii(h) ? 2 : 1;
  }
  function estimateConfirmDate(h, applyDate) {
    // 15:00 后或非交易日提交顺延至下一开放日，再按 T+N 确认（QDII 默认 T+2）
    let d = applyDate || beijingNow();
    const hasClock = d && typeof d.getHours === 'function' && (d.getHours() || d.getMinutes() || d.getSeconds());
    if (hasClock && minutesOfDay(d) >= 15 * 60) d = new Date(d.getFullYear(), d.getMonth(), d.getDate() + 1);
    return addTradingDays(nextTradingDay(d), confirmDaysOf(h));
  }
  function redemptionArrivalDays(h) {
    return isQdii(h) ? 10 : 7;
  }
  function estimateRedeemArrival(h, applyDate) {
    let d = applyDate || beijingNow();
    const hasClock = d && typeof d.getHours === 'function' && (d.getHours() || d.getMinutes() || d.getSeconds());
    if (hasClock && minutesOfDay(d) >= 15 * 60) d = new Date(d.getFullYear(), d.getMonth(), d.getDate() + 1);
    const base = nextTradingDay(d);
    return addTradingDays(base, redemptionArrivalDays(h));
  }
  function settlementDatesText(h, now) {
    const n = now || beijingNow();
    const cd = estimateConfirmDate(h, n);
    const ad = estimateRedeemArrival(h, n);
    return (isQdii(h) ? 'QDII' : '普通基金') + '：预计 ' + dateStr(cd) + ' 确认（T+' + confirmDaysOf(h) + '），赎回到账最迟 ' + dateStr(ad) + '（T+' + redemptionArrivalDays(h) + '，以销售机构为准）';
  }
  function feeConfigured(h) {
    if (!h) return false;
    return ['buyFeeRate', 'redeemLt7', 'redeemLt30', 'redeemLt180', 'redeemGe180'].some(function (k) { return finite(num(h[k])) && num(h[k]) >= 0; });
  }
  // 按基金类型与份额类别补全默认费率（不覆盖已手工录入的任何档位）；仅作估算，实际以基金合同/销售平台为准。
  function defaultFeeSchedule(h) {
    const ex = !!(h && h.exchangeTraded);
    const ft = String((h && h.fundType) || 'other').toLowerCase();
    const sc = shareClass(h);
    if (ex) return { buy: 0, r7: 0, r30: 0, r180: 0, rge: 0, note: '场内交易不适用场外申赎费' };
    if (ft === 'money') return { buy: 0, r7: 0, r30: 0, r180: 0, rge: 0, note: '货币基金通常无申赎费' };
    if (sc === 'C' || sc === 'E' || sc === 'I') {
      if (ft === 'bond') return { buy: 0, r7: 0.015, r30: 0, r180: 0, rge: 0, note: '债券/C类默认：7天内1.5%，满7天0' };
      return { buy: 0, r7: 0.015, r30: 0, r180: 0, rge: 0, note: (isQdii(h) ? 'QDII/C类' : '权益/C类') + '默认：无申购费，7天内1.5%，满7天0' };
    }
    if (ft === 'bond') return { buy: 0.0008, r7: 0.015, r30: 0.001, r180: 0.0005, rge: 0, note: '债券/A类默认：申购0.08%，赎回7天1.5%/30天0.1%/180天0.05%' };
    if (isQdii(h) || ft === 'qdii') return { buy: 0.0015, r7: 0.015, r30: 0.005, r180: 0.0025, rge: 0, note: 'QDII/A类默认：申购0.15%，赎回7天1.5%/30天0.5%/180天0.25%' };
    if (ft === 'other' && !sc) return { buy: 0.0015, r7: 0.015, r30: 0.01, r180: 0.005, rge: 0, note: '未指定类型默认：申购0.15%，赎回7天1.5%/30天1%/180天0.5%' };
    return { buy: 0.0015, r7: 0.015, r30: 0.0075, r180: 0.005, rge: 0, note: '权益/指数/A类默认：申购0.15%，赎回7天1.5%/30天0.75%/180天0.5%' };
  }
  function autoFillFundFees(h) {
    if (!h || feeConfigured(h)) return false;
    const d = defaultFeeSchedule(h);
    h.buyFeeRate = d.buy; h.redeemLt7 = d.r7; h.redeemLt30 = d.r30; h.redeemLt180 = d.r180; h.redeemGe180 = d.rge;
    h.feeAuto = true; h.feeSourceNote = d.note;
    return true;
  }
  function shareClass(h) {
    const sc = String((h && h.shareClass) || '').trim().toUpperCase();
    if (sc === 'A' || sc === 'C' || sc === 'E' || sc === 'I') return sc;
    const n = String((h && h.name) || '').trim();
    if (/A类|人民币A|A$/i.test(n)) return 'A';
    if (/C类|人民币C|C$/i.test(n)) return 'C';
    if (/E类|E$/i.test(n)) return 'E';
    if (/I类|I$/i.test(n)) return 'I';
    return 'U';
  }
  function buyFeeRate(h) {
    if (h && finite(num(h.buyFeeRate)) && num(h.buyFeeRate) >= 0) return num(h.buyFeeRate);
    if (h && h.exchangeTraded) return 0;
    if (shareClass(h) === 'C') return 0;
    return 0.0015;
  }
  // 外扣法：净申购金额 = 申购金额/(1+费率)，申购费用 = 申购金额 - 净申购金额
  function buyFeeAmount(h, amount) {
    if (!(amount > 0)) return 0;
    const r = buyFeeRate(h);
    if (r <= 0) return 0;
    return amount - amount / (1 + r);
  }
  // 场内 ETF / 股票交易费用估算：佣金（含最低佣金）+ 过户费（股票双向）+ 印花税（仅股票卖出）。
  // 默认：佣金万2.5、最低5元、过户费0.001%、印花税0.05%（2023-08-28 起减半）；ETF 免印花税与过户费，实际以券商回单为准。
  function exchangeFeeQuote(amount, side, kind, opts) {
    const amt = num(amount);
    if (!(amt > 0)) return { ok: false, error: '请输入大于 0 的成交金额' };
    if (amt > 1e12) return { ok: false, error: '成交金额过大' };
    const o = opts || {};
    function rate(v, dft, max) { const n = num(v); return (finite(n) && n >= 0 && n <= max) ? n : dft; }
    const isEtf = kind === 'etf' || kind === true;
    const sell = side === 'sell';
    const commissionPct = rate(o.commissionPct, 0.025, 1);
    const minCommission = rate(o.minCommission, 5, 1000);
    const stampPct = rate(o.stampPct, 0.05, 1);
    const transferPct = rate(o.transferPct, 0.001, 0.1);
    const commission = round2(Math.max(amt * commissionPct / 100, minCommission));
    const transfer = isEtf ? 0 : round2(amt * transferPct / 100);
    const stamp = (!isEtf && sell) ? round2(amt * stampPct / 100) : 0;
    const total = round2(commission + transfer + stamp);
    return {
      ok: true, amount: round2(amt), kind: isEtf ? 'etf' : 'stock', side: sell ? 'sell' : 'buy',
      commission: commission, transfer: transfer, stamp: stamp, total: total,
      ratePct: amt > 0 ? total / amt * 100 : 0,
      net: sell ? round2(amt - total) : round2(amt + total),
      commissionPct: commissionPct, minCommission: minCommission, stampPct: stampPct, transferPct: transferPct
    };
  }
  // ---------------- 基金公告：限购 / 暂停申赎 / 巨额赎回 ----------------
  function stripHtmlText(s) {
    return String(s == null ? '' : s).replace(/<[^>]*>/g, ' ').replace(/&nbsp;/g, ' ').replace(/&amp;/g, '&').replace(/\s+/g, ' ').trim();
  }
  function parseAnnouncementLimitAmount(content) {
    const s = stripHtmlText(content).replace(/\s+/g, '');
    if (!s) return 0;
    let m = s.match(/金额[（(]单位[：:]\s*(万元|元)[）)]\s*([\d,]+(?:\.\d+)?)/);
    if (m) { const n = Number(m[2].replace(/,/g, '')); if (isFinite(n) && n > 0) return m[1] === '万元' ? n * 10000 : n; }
    const pats = [
      /(?:限制|调整)[^。；]{0,100}?金额[^0-9]{0,40}?([\d,]+(?:\.\d+)?)(万元|元)/,
      /(?:申购|定投|转换转入)[^。；]{0,60}?(?:不超过|上限为|限额为|限制为)[^0-9]{0,20}?([\d,]+(?:\.\d+)?)(万元|元)/,
      /(?:限制|调整)[^。；]{0,100}?([\d,]+(?:\.\d+)?)(万元|元)[^。；]{0,20}(?:申购|定投|转换转入)/
    ];
    for (let i = 0; i < pats.length; i++) {
      m = s.match(pats[i]);
      if (m) { const n = Number(m[1].replace(/,/g, '')); if (isFinite(n) && n > 0) return m[2] === '万元' ? n * 10000 : n; }
    }
    return 0;
  }
  function scopedOnlyAnnouncementTitle(title) {
    const t = stripHtmlText(title || '');
    if (!t) return false;
    if (/(?:直销|代销|销售|特定|部分|个别)[^。；]{0,8}机构[^。；]{0,20}暂停/.test(t)) return true;
    if (t.indexOf('非港股通交易日') >= 0) return true;
    if (t.indexOf('港股通交易日') >= 0 && t.indexOf('暂停') >= 0) return true;
    if (/仅[^。；]{0,16}(?:直销|代销|销售|特定|部分|个别)[^。；]{0,8}(?:机构|渠道)/.test(t)) return true;
    return false;
  }
  function classifyFundAnnouncement(title, content) {
    const t = stripHtmlText(title || '');
    const out = { relevant: false, purchase: '', redeem: '', giant: false, limitAmount: 0, limitUnknown: false, scoped: false };
    if (!t) return out;
    // 仅限直销/代销等特定渠道或仅非港股通交易日暂停：不当作全渠道暂停，避免错误阻断常规申购
    if (scopedOnlyAnnouncementTitle(t)) {
      if (t.indexOf('暂停') >= 0 || t.indexOf('限制') >= 0) { out.scoped = true; out.relevant = true; }
      return out;
    }
    // 排除销售机构终止/代销合作等与基金本身申赎状态无关的公告
    if (/终止.*(?:销售|代销|办理)|销售业务|代销机构|销售机构/.test(t) && !/暂停.*赎回|恢复.*申购/.test(t)) return out;
    if (/巨额赎回/.test(t)) { out.giant = true; out.relevant = true; }
    const pm = t.match(/暂停([^。；]{0,20}?)申购/);
    if (pm && !/恢复/.test(t)) out.purchase = /大额/.test(pm[1]) ? 'limit' : 'pause';
    else if (/限制[^。；]{0,24}?(?:申购|定投|转换转入)|限制申购|暂停大额申购|调整[^。；]{0,24}?大额申购/.test(t) && !/恢复/.test(t)) out.purchase = 'limit';
    else if (/恢复[^。；]{0,24}?(?:申购|定投|转换转入)|取消[^。；]{0,24}?(?:大额)?申购限制/.test(t)) out.purchase = 'resume';
    if (/暂停[^。；]{0,24}?赎回/.test(t) && !/恢复/.test(t)) out.redeem = 'pause';
    else if (/恢复[^。；]{0,24}?赎回/.test(t)) out.redeem = 'resume';
    if (out.purchase || out.redeem || out.giant) out.relevant = true;
    if (out.purchase === 'limit') {
      out.limitAmount = parseAnnouncementLimitAmount(content || '');
      out.limitUnknown = !(out.limitAmount > 0);
    }
    return out;
  }
  async function fetchFundAnnouncementState(fund) {
    const code = String((fund && fund.code) || '').trim();
    if (!/^\d{6}$/.test(code)) return { ok: false, error: '基金代码无效' };
    const hdr = { Referer: 'https://fundf10.eastmoney.com/', 'User-Agent': 'Mozilla/5.0' };
    try {
      const url = 'https://api.fund.eastmoney.com/f10/JJGG?callback=&fundcode=' + encodeURIComponent(code) + '&pageIndex=1&pageSize=10&type=5';
      const r = await nativeFetch(url, { headers: hdr, charset: 'UTF-8', timeout: 10000 });
      if (!r || !r.ok) return { ok: false, error: '公告列表获取失败' };
      const j = JSON.parse(r.body);
      const list = Array.isArray(j.Data) ? j.Data : [];
      let purchase = '', redeem = '', giant = null, chosen = null, scoped = null;
      for (let i = 0; i < list.length; i++) {
        const a = list[i] || {};
        const c = classifyFundAnnouncement(a.TITLE, '');
        if (c.scoped) { if (!scoped) scoped = a; continue; }
        if (!c.relevant) continue;
        if (!purchase && c.purchase) { purchase = c.purchase; if (c.purchase === 'limit' && !chosen) chosen = a; }
        if (!redeem && c.redeem) redeem = c.redeem;
        if (!giant && c.giant) { giant = a; if (!chosen) chosen = a; }
        if (purchase && redeem && giant) break;
      }
      let content = '', limitAmount = 0, limitUnknown = false;
      if (chosen && chosen.ID) {
        try {
          const cu = 'https://np-cnotice-fund.eastmoney.com/api/content/ann?art_code=' + encodeURIComponent(chosen.ID) + '&client_source=web&page_index=1';
          const cr = await nativeFetch(cu, { headers: hdr, charset: 'UTF-8', timeout: 10000 });
          if (cr && cr.ok) { const cj = JSON.parse(cr.body); content = String((cj.data && cj.data.notice_content) || ''); }
        } catch (e) { /* 正文失败时仍应用标题结论 */ }
      }
      if (purchase === 'limit') { limitAmount = parseAnnouncementLimitAmount(content); limitUnknown = !(limitAmount > 0); }
      let latest = chosen || scoped || null;
      if (!latest) for (let i = 0; i < list.length; i++) if (classifyFundAnnouncement((list[i] || {}).TITLE, '').relevant) { latest = list[i]; break; }
      return {
        ok: true, purchase: purchase, redeem: redeem, giant: !!giant, giantDate: giant ? String(giant.PUBLISHDATEDesc || String(giant.PUBLISHDATE || '').slice(0, 10)) : '',
        limitAmount: limitAmount, limitUnknown: limitUnknown, scopeLimited: !!scoped,
        date: latest ? String(latest.PUBLISHDATEDesc || String(latest.PUBLISHDATE || '').slice(0, 10)) : '',
        title: latest ? String(latest.TITLE || '') : '', artCode: latest ? String(latest.ID || '') : '',
        totalMatched: (purchase ? 1 : 0) + (redeem ? 1 : 0) + (giant ? 1 : 0)
      };
    } catch (e) {
      return { ok: false, error: String(e && e.message ? e.message : e) };
    }
  }
  function applyFundAnnouncement(fund, r, now) {
    if (!fund || !r || !r.ok) return false;
    now = now || beijingNow();
    const today = dateStr(now);
    const prevNote = String(fund.annNote || '');
    if (r.purchase === 'resume') { fund.purchasePaused = false; if (fund.annLimit) fund.maxDailyBuy = 0; fund.annLimit = false; fund.annApproxLimit = false; }
    else if (r.purchase === 'pause') { fund.purchasePaused = true; if (fund.annLimit) fund.maxDailyBuy = 0; fund.annLimit = false; fund.annApproxLimit = false; }
    else if (r.purchase === 'limit') {
      fund.purchasePaused = false; fund.annLimit = true;
      if (r.limitAmount > 0) { fund.maxDailyBuy = r.limitAmount; fund.annApproxLimit = false; }
      else { if (!(num(fund.maxDailyBuy) > 0)) fund.maxDailyBuy = 1000; fund.annApproxLimit = true; }
    }
    if (r.redeem === 'pause') fund.redeemPaused = true;
    else if (r.redeem === 'resume') fund.redeemPaused = false;
    // 旧版曾把“仅直销机构暂停/非港股通交易日暂停”误记为全渠道暂停；刷新到限定范围公告时撤销旧自动标记
    if (r.scopeLimited && !r.purchase && fund.purchasePaused && prevNote.indexOf('暂停申购') >= 0) {
      fund.purchasePaused = false; fund.annLimit = false; fund.annApproxLimit = false; fund.maxDailyBuy = 0;
    }
    if (r.scopeLimited && !r.redeem && fund.redeemPaused && prevNote.indexOf('暂停赎回') >= 0) fund.redeemPaused = false;
    if (r.giant && r.giantDate) {
      const gd = parseDateOnly(r.giantDate);
      const td = parseDateOnly(today);
      if (gd && td && (td.getTime() - gd.getTime()) / 86400000 <= 30) fund.giantRedemptionDate = r.giantDate;
    }
    fund.annUpdatedAt = dateTimeStr(now); fund.annDate = r.date || ''; fund.annTitle = r.title || ''; fund.annCode = r.artCode || '';
    const parts = [];
    if (fund.purchasePaused) parts.push('暂停申购');
    else if (num(fund.maxDailyBuy) > 0) parts.push('限购¥' + fmtMoney(num(fund.maxDailyBuy)) + (fund.annApproxLimit ? '（公告限额未解析，保守估算）' : ''));
    if (fund.redeemPaused) parts.push('暂停赎回');
    if (fund.giantRedemptionDate) parts.push(r.giantDate + ' 巨额赎回');
    fund.annNote = parts.length ? parts.join(' · ') : (r.scopeLimited ? '仅限特定渠道/日期（直销机构、非港股通日等）暂停；常规申赎不受影响' : '最近销售类公告未涉及申赎限制');
    return true;
  }

  function roleLabel(r) {
    return r === 'core' ? '核心' : (r === 'value' ? '价值' : (r === 'reversal' ? '反转' : '趋势'));
  }
  function roleOf(h, explicit) {
    if (explicit === 'core' || explicit === 'value' || explicit === 'trend' || explicit === 'reversal') return explicit;
    const n = [h.name, h.indexName, h.group, h.etfName].map(function (x) { return String(x || ''); }).join(' ');
    if (/纳斯达克|纳指|标普|沪深300|中证|红利|上证50|创业板|科创50/.test(n)) return 'core';
    if (!h.etfCode && !h.proxyCode && /混合|主动|精选|成长|灵活配置/.test(n)) return 'value';
    return 'trend';
  }
  function feeRateForAge(age, h) {
    if (h) {
      if (age < 7 && finite(num(h.redeemLt7)) && num(h.redeemLt7) >= 0) return num(h.redeemLt7);
      if (age >= 7 && age < 30 && finite(num(h.redeemLt30)) && num(h.redeemLt30) >= 0) return num(h.redeemLt30);
      if (age >= 30 && age < 180 && finite(num(h.redeemLt180)) && num(h.redeemLt180) >= 0) return num(h.redeemLt180);
      if (age >= 180 && finite(num(h.redeemGe180)) && num(h.redeemGe180) >= 0) return num(h.redeemGe180);
      if (feeConfigured(h)) return 0;
    }
    if (age < 7) return 0.015;
    if (age < 30) return 0.01;
    if (age < 180) return 0.005;
    return 0;
  }
  function holdingFeeInfo(data, code, cur, now, guardDays, qdii) {
    // 持有时间 = 赎回确认日 - 申购确认日；普通 T+1、QDII T+2（可用基金档案 confirmDays 覆盖）。
    // 红利再投份额继承原份额确认日（2027-01-01 起规则，按金额比例分摊）；现金分红不新建 lot。
    const pf = data.portfolio || {};
    const h = findFundMeta(data, code) || {};
    const isQ = qdii || isQdii(h);
    const applyDate = new Date(now.getFullYear(), now.getMonth(), now.getDate());
    const sellConfirm = estimateConfirmDate(h, applyDate);
    const todayStr = dateStr(now);
    const openings = Array.isArray(pf.openings) ? pf.openings.filter(function (o) { return o && o.code === code && num(o.amount) > 0; }) : [];
    const trades = Array.isArray(pf.trades) ? pf.trades.filter(function (t) {
      if (!t || t.code !== code || String(t.date || '') > todayStr) return false;
      return tradeConfirmed(t); // 待确认/已撤单/失败均不参与持有期与费用批次
    }).slice() : [];
    trades.sort(function (a, b) {
      const da = String(a.date || ''), db = String(b.date || '');
      if (da !== db) return da < db ? -1 : 1;
      const ca = Number(a.createdAt || 0), cb = Number(b.createdAt || 0);
      return ca - cb;
    });
    function confirmOf(t, d) {
      const cd = parseDateOnly(t.confirmDate);
      return cd || estimateConfirmDate(h, d);
    }
    const lots = [];
    const openDateStr = pf.openingDate || (data.config && data.config.holdingsBaseDate) || todayStr;
    const openDate = parseDateOnly(openDateStr) || applyDate;
    openings.forEach(function (o) {
      const snapshot = !!o.snapshot || String(o.note || '').indexOf('期初快照') >= 0;
      const d = parseDateOnly(o.date) || openDate;
      lots.push({ date: d, confirmDate: d, amount: num(o.amount), snapshot: snapshot });
    });
    function consumeFefo(amount) {
      let remain = amount;
      for (let i = 0; i < lots.length && remain > 0; i++) {
        const take = Math.min(lots[i].amount, remain);
        lots[i].amount -= take; remain -= take;
      }
    }
    trades.forEach(function (t) {
      const ty = String(t.type || '').toLowerCase();
      const a = num(t.amount) || 0;
      const d = parseDateOnly(t.date) || openDate;
      if (ty === 'buy') {
        if (a > 0) lots.push({ date: d, confirmDate: confirmOf(t, d), amount: a, snapshot: false });
      } else if (ty === 'dividend') {
        if (a > 0) {
          let total = 0; lots.forEach(function (l) { if (l.amount > 0) total += l.amount; });
          if (total <= 0) lots.push({ date: d, confirmDate: estimateConfirmDate(h, d), amount: a, snapshot: false });
          else {
            const adds = []; let allocated = 0;
            lots.forEach(function (l) {
              if (l.amount <= 0) return;
              const part = a * l.amount / total;
              if (part > 0) { adds.push({ date: l.date, confirmDate: l.confirmDate, amount: part, snapshot: l.snapshot }); allocated += part; }
            });
            if (a > allocated + 0.0001) adds.push({ date: d, confirmDate: estimateConfirmDate(h, d), amount: a - allocated, snapshot: false });
            adds.forEach(function (x) { lots.push(x); });
          }
        } else if (a < 0) consumeFefo(-a);
      } else if (ty === 'cashdividend') {
        if (a > 0) consumeFefo(a);
      } else if (ty === 'sell') {
        consumeFefo(a);
      }
    });
    let sum = 0; lots.forEach(function (l) { sum += l.amount; });
    if (Math.abs(sum - cur) > 0.01) {
      if (!lots.length) lots.push({ date: openDate, confirmDate: openDate, amount: cur, snapshot: true });
      else { lots[0].amount += cur - sum; if (lots[0].amount < 0) lots[0].amount = 0; }
    }
    lots.sort(function (a, b) { return a.confirmDate.getTime() - b.confirmDate.getTime(); });
    let hasLot = false, allSnapshot = true;
    lots.forEach(function (l) { if (l.amount > 0.0001) { hasLot = true; if (!l.snapshot) allSnapshot = false; } });
    function ageOf(l) {
      if (l.snapshot) return Math.max(7, guardDays);
      let age = (sellConfirm.getTime() - l.confirmDate.getTime()) / 86400000;
      if (age < 0) age = 0;
      return age;
    }
    let eligible = 0, ageSum = 0, ageW = 0;
    lots.forEach(function (l) {
      if (l.amount <= 0.0001) return;
      const age = ageOf(l);
      ageSum += age * l.amount; ageW += l.amount;
      if (guardDays <= 0 || age >= guardDays) eligible += l.amount;
    });
    if (eligible > cur) eligible = cur;
    const heldDays = ageW > 0 ? ageSum / ageW : NaN;
    let feeSum = 0, feeBase = 0;
    let remain = Math.min(cur, eligible);
    for (let i = 0; i < lots.length && remain > 0; i++) {
      const l = lots[i]; if (l.amount <= 0) continue;
      const age = ageOf(l);
      if (guardDays > 0 && age < guardDays) continue;
      const take = Math.min(l.amount, remain);
      feeSum += feeRateForAge(age, h) * take;
      feeBase += take; remain -= take;
    }
    const feeRate = feeBase > 0 ? feeSum / feeBase : feeRateForAge(Math.max(0, finite(heldDays) ? heldDays : 0), h);
    return { heldDays: heldDays, eligible: eligible, snapshotHeld: hasLot && allSnapshot, feeRate: feeRate };
  }
  function settlementText(qdii) {
    return qdii ? 'QDII：T+2 确认，到账常见 T+10 内（以销售机构为准）' : '普通基金：T+1 确认，到账最迟 T+7 个工作日（股混常见 T+4–T+5，以销售机构为准）';
  }
  function feeNoteFor(fc, guardDays, amount, h, qdii) {
    const cls = shareClass(h); const clsLabel = cls === 'A' ? 'A类' : (cls === 'C' ? 'C类' : (cls === 'E' ? 'E类' : (cls === 'I' ? 'I类' : '未识别份额')));
    const ratePct = (fc.feeRate * 100).toFixed(2) + '%';
    const feeAmt = round2(amount * fc.feeRate);
    const src = h && h.feeAuto ? '按基金类型默认费率补全（以合同为准）' : (feeConfigured(h) ? '按基金档案费率' : '费率未配置，按默认档位估算');
    if (fc.snapshotHeld) {
      return '期初快照持仓按已满 ' + Math.max(7, guardDays) + ' 天处理（未录入实际买入日，费率 ' + ratePct + '，约 ¥' + feeAmt.toFixed(2) + '；' + src + '）；' + clsLabel + '；' + settlementText(qdii);
    }
    if (fc.feeRate > 0) {
      const guardTxt = guardDays <= 0 ? '（未开启持有期冻结，仅提示费用，不拦卖单）' : '';
      return '持有约 ' + Math.round(finite(fc.heldDays) ? fc.heldDays : 0) + ' 天，预估赎回费 ' + ratePct + '（约 ¥' + feeAmt.toFixed(2) + '）' + guardTxt + '；' + clsLabel + '；' + src + '；' + settlementText(qdii);
    }
    return '持有满 ' + Math.max(0, guardDays) + ' 天，预估赎回费 ¥0.00；' + clsLabel + '；' + src + '；' + settlementText(qdii);
  }
  function windowStatus(now, tradingDay) {
    if (!tradingDay || !isTradingDay(now)) return '休市 · 仅供下一交易日预排';
    const m = minutesOfDay(now);
    if (m < 14 * 60 + 30) return '14:30 前 · 预演（未到决策窗口）';
    if (m < 15 * 60) return '14:30–15:00 · 决策窗口（15:00 前可提交）';
    return '15:00 后 · 今日已截止，仅供下一交易日预排';
  }
  function isActionableWindow(now, tradingDay) {
    if (!tradingDay || !isTradingDay(now)) return false;
    const m = minutesOfDay(now);
    return m >= 14 * 60 + 30 && m < 15 * 60;
  }
  // ---- 估值映射（每只持仓自带 valuationType，不再写死基金代码） ----
  function valuationTypeOf(h) {
    if (!h) return 'none';
    const vt = String(h.valuationType || '').toLowerCase();
    if (vt === 'etf' || vt === 'ndx' || vt === 'board' || vt === 'none') return vt;
    if (String(h.etfCode || '').trim().length === 6) return 'etf';
    if (/纳斯达克|纳指/.test(String(h.indexName || '') + String(h.name || ''))) return 'ndx';
    return 'none';
  }
  function valuationLabelOf(h) {
    const vt = valuationTypeOf(h);
    if (vt === 'ndx') return '纳指100';
    if (vt === 'etf') return '场内ETF';
    if (vt === 'board') return String(h.valuationName || '板块均值');
    return '不估值';
  }
  // 常见指数/主题 → 场内 ETF 代理（通用内置映射，按名称/跟踪指数匹配；不针对具体基金代码）
  const PROXY_HINTS = [
    { re: /纳斯达克100|纳指100|NASDAQ\s*100/i, code: '513100', label: '513100 纳指ETF（代理）' },
    { re: /纳斯达克|纳指/i, code: '513100', label: '513100 纳指ETF（代理）' },
    { re: /标普500|标普/i, code: '513500', label: '513500 标普500ETF（代理）' },
    { re: /沪深300/, code: '510300', label: '510300 沪深300ETF（代理）' },
    { re: /中证500/, code: '510500', label: '510500 中证500ETF（代理）' },
    { re: /中证1000/, code: '512100', label: '512100 中证1000ETF（代理）' },
    { re: /创业板/, code: '159915', label: '159915 创业板ETF（代理）' },
    { re: /科创50/, code: '588000', label: '588000 科创50ETF（代理）' },
    { re: /红利/, code: '510880', label: '510880 红利ETF（代理）' },
    { re: /稀有金属|小金属|稀土/, code: '159608', label: '159608 稀有金属ETF（代理）' },
    { re: /有色金属|有色/, code: '159876', label: '159876 有色ETF（代理）' },
    { re: /黄金|贵金属/, code: '518880', label: '518880 黄金ETF（代理）' },
    { re: /电网|电力设备/, code: '562720', label: '562720 电网设备ETF（代理）' },
    { re: /电子|半导体|芯片/, code: '515260', label: '515260 电子ETF（代理）' },
    { re: /化工/, code: '516120', label: '516120 化工ETF（代理）' },
    { re: /白酒/, code: '512690', label: '512690 酒ETF（代理）' },
    { re: /食品饮料|消费/, code: '159928', label: '159928 消费ETF（代理）' },
    { re: /证券|券商/, code: '512000', label: '512000 券商ETF（代理）' },
    { re: /医药|医疗/, code: '512010', label: '512010 医药ETF（代理）' },
    { re: /军工|国防/, code: '512660', label: '512660 军工ETF（代理）' },
    { re: /光伏/, code: '515790', label: '515790 光伏ETF（代理）' },
    { re: /新能源车|新能车|新能源汽车/, code: '515030', label: '515030 新能源车ETF（代理）' }
  ];
  // 持仓代理 K 线（跟踪 ETF / 常见指数代理），用于数据审计与短线止损止盈，与桌面端同口径
  function resolveProxy(h) {
    if (!h) return null;
    let code = String(h.proxyCode || h.etfCode || '').trim();
    let label = String(h.proxyLabel || h.etfName || '').trim();
    const mk = function (c, lb) {
      const pre = c.charAt(0) === '5' ? 'sh' : 'sz';
      return { code: c, sym: pre + c, secid: (pre === 'sh' ? '1.' : '0.') + c, sina: pre + c, label: lb || ('对应ETF ' + c) };
    };
    if (code.length === 6) return mk(code, label);
    const nm = [h.name, h.indexName, h.group, h.etfName].map(function (x) { return String(x || ''); }).join(' ');
    for (let i = 0; i < PROXY_HINTS.length; i++) if (PROXY_HINTS[i].re.test(nm)) return mk(PROXY_HINTS[i].code, PROXY_HINTS[i].label);
    return null;
  }

  // ---- 技术指标（与桌面端 Quant.Analyze 同公式） ----
  function smaSeries(vals, n) {
    const out = new Array(vals.length).fill(NaN); let sum = 0, cnt = 0;
    for (let i = 0; i < vals.length; i++) {
      const v = vals[i];
      if (finite(v)) { sum += v; cnt++; }
      if (i >= n) { const old = vals[i - n]; if (finite(old)) { sum -= old; cnt--; } }
      if (i >= n - 1 && cnt === n) out[i] = sum / n;
    }
    return out;
  }
  function emaSeries(vals, n) {
    const out = new Array(vals.length).fill(NaN);
    const k = 2 / (n + 1); let prev = NaN;
    for (let i = 0; i < vals.length; i++) {
      const v = vals[i]; if (!finite(v)) { out[i] = prev; continue; }
      prev = finite(prev) ? v * k + prev * (1 - k) : v; out[i] = prev;
    }
    return out;
  }
  function macdSeries(closes) {
    const e12 = emaSeries(closes, 12), e26 = emaSeries(closes, 26);
    const dif = closes.map(function (_, i) { return e12[i] - e26[i]; });
    const dea = emaSeries(dif, 9);
    const hist = dif.map(function (v, i) { return (v - dea[i]) * 2; });
    return { dif: dif, dea: dea, hist: hist };
  }
  function rsiAt(closes, n) {
    if (closes.length <= n) return NaN;
    let gain = 0, loss = 0;
    for (let i = 1; i <= n; i++) { const ch = closes[i] - closes[i - 1]; if (ch > 0) gain += ch; else loss -= ch; }
    let ag = gain / n, al = loss / n;
    for (let i = n + 1; i < closes.length; i++) {
      const ch = closes[i] - closes[i - 1]; const g = ch > 0 ? ch : 0, l = ch < 0 ? -ch : 0;
      ag = (ag * (n - 1) + g) / n; al = (al * (n - 1) + l) / n;
    }
    if (al <= 1e-12) return 100;
    const rs = ag / al; return 100 - 100 / (1 + rs);
  }
  function atrAt(bars, n) {
    if (bars.length < n) return NaN;
    let sum = 0; const trs = [];
    for (let i = 0; i < bars.length; i++) {
      const b = bars[i]; let tr;
      if (i === 0) tr = b.high - b.low;
      else tr = Math.max(b.high - b.low, Math.max(Math.abs(b.high - bars[i - 1].close), Math.abs(b.low - bars[i - 1].close)));
      trs.push(tr);
    }
    for (let i = bars.length - n; i < bars.length; i++) sum += trs[i];
    return sum / n;
  }
  function analyzeBars(bars) {
    if (!bars || bars.length < 20) return { ok: false, bars: bars ? bars.length : 0, error: 'K线不足20根，无法计算指标' };
    const clean = bars.filter(function (b) { return b && finite(b.close) && finite(b.high) && finite(b.low); });
    if (clean.length < 20) return { ok: false, bars: clean.length, error: 'K线有效数据不足20根' };
    const closes = clean.map(function (b) { return b.close; });
    const n = clean.length, last = n - 1;
    const ma5 = smaSeries(closes, 5), ma10 = smaSeries(closes, 10), ma20 = smaSeries(closes, 20), ma60 = smaSeries(closes, 60);
    const macd = macdSeries(closes);
    const atr = atrAt(clean, 14);
    const c = closes[last];
    let hh20 = -Infinity, ll20 = Infinity, hh60 = -Infinity, ll60 = Infinity;
    for (let i = Math.max(0, n - 20); i < n; i++) { if (clean[i].high > hh20) hh20 = clean[i].high; if (clean[i].low < ll20) ll20 = clean[i].low; }
    for (let i = Math.max(0, n - 60); i < n; i++) { if (clean[i].high > hh60) hh60 = clean[i].high; if (clean[i].low < ll60) ll60 = clean[i].low; }
    const atrPct = c > 0 && finite(atr) ? atr / c * 100 : NaN;
    let score = 50;
    if (finite(ma20[last])) { if (c > ma20[last]) score += 10; else score -= 8; }
    if (finite(ma5[last]) && finite(ma20[last]) && ma5[last] > ma20[last]) score += 6;
    if (finite(ma60[last]) && finite(ma20[last])) { if (ma20[last] > ma60[last]) score += 6; else score -= 4; }
    if (macd.hist[last] > 0) score += 8; else score -= 6;
    if (macd.dif[last] > macd.dea[last]) score += 4;
    const rsi14 = rsiAt(closes, 14);
    if (finite(rsi14)) { if (rsi14 >= 45 && rsi14 <= 70) score += 6; else if (rsi14 > 75) score -= 8; else if (rsi14 < 30) score += 4; }
    return {
      ok: true, bars: n, close: c, date: String(clean[last].date || ''),
      ma5: ma5[last], ma10: ma10[last], ma20: ma20[last], ma60: ma60[last],
      ma20Prev: n >= 26 ? ma20[n - 6] : NaN, ma60Prev: n >= 66 ? ma60[n - 6] : NaN,
      macdDif: macd.dif[last], macdDea: macd.dea[last], macdHist: macd.hist[last], macdHistPrev: n >= 2 ? macd.hist[last - 1] : NaN,
      rsi14: rsi14, atr14: atr, atrPct: atrPct,
      high20: hh20, low20: ll20, high60: hh60, low60: ll60,
      drawFromHigh20: hh20 > 0 ? (c / hh20 - 1) * 100 : NaN,
      mom20: n > 20 ? (c / closes[n - 21] - 1) * 100 : NaN,
      score: Math.max(0, Math.min(100, score))
    };
  }
  const klineMem = {};
  const KLINE_TTL_MS = 120000;

  async function fetchSnapshot(config) {
    config = config || {};
    const now = beijingNow();
    const today = dateStr(now);
    const warnings = [];
    const warn = function (s) { if (s) warnings.push(s); };

    // 阶段 1：指数/板块 + 3 条 K 线 + 纳指100 并行
    const klineDefs = [['1.000001', 'sh000001', 'sh000001'], ['0.399001', 'sz399001', 'sz399001'], ['1.000300', 'sh000300', 'sh000300']];
    const [emRes, shK, szK, hsK, ndxRes] = await Promise.all([
      nativeFetch(EM_ULIST + INDEX_SECIDS + ',' + BOARD_SECIDS, { headers: { Referer: 'https://quote.eastmoney.com/' }, charset: 'UTF-8', timeout: 12000 }).catch(function (e) { return { ok: false, body: '', err: String(e) }; }),
      fetchKline(klineDefs[0][0], klineDefs[0][1], klineDefs[0][2]),
      fetchKline(klineDefs[1][0], klineDefs[1][1], klineDefs[1][2]),
      fetchKline(klineDefs[2][0], klineDefs[2][1], klineDefs[2][2]),
      nativeFetch('https://hq.sinajs.cn/list=gb_ndx', { headers: { Referer: 'https://finance.sina.com.cn/' }, charset: 'GBK', timeout: 10000 }).catch(function () { return { ok: false, body: '' }; })
    ]);

    let indices = [];
    let bp = {};
    let coreOk = false;
    let shF62 = NaN, szF62 = NaN;
    let emMainFlow = NaN;
    if (emRes.ok) {
      try {
        const j = JSON.parse(emRes.body);
        const diff = ((j || {}).data || {}).diff;
        if (Array.isArray(diff)) {
          for (let i = 0; i < diff.length; i++) {
            const d = diff[i];
            const code = String(d.f12 || '');
            const name = String(d.f14 || '').replace(/\s+/g, '');
            if (!name) continue;
            if (code.indexOf('BK') === 0) { bp[code] = num(d.f3); continue; }
            const row = {
              code: code, name: name, price: num(d.f2), pct: num(d.f3),
              amount: finite(num(d.f6)) ? num(d.f6) / 1e8 : NaN,
              up: num(d.f104), down: num(d.f105)
            };
            indices.push(row);
            if (code === '000001') shF62 = num(d.f62);
            if (code === '399001') szF62 = num(d.f62);
          }
          coreOk = indices.length > 0;
        }
      } catch (e) { warn('行情:解析失败'); }
    }
    let degraded = !coreOk;
    let tencentFallback = false, sinaFallback = false;

    const klineMetrics = calculateKlineMetrics(shK.bars, szK.bars, hsK.bars, now, today);
    if (!shK.bars.length) warn('K线:获取失败');
    let tradeDate = klineMetrics.tradeDate;
    if (!tradeDate) tradeDate = isWeekday(now) ? today : dateStr(new Date(now.getTime() - 86400000));

    // 阶段 2：指数兜底（如需要）+ 涨跌停池/分布
    let fallbackIndicesPromise = null;
    if (degraded) {
      fallbackIndicesPromise = (async function () {
        let list = [];
        try {
          const r = await nativeFetch('https://qt.gtimg.cn/q=sh000001,sz399001,sz399006,sh000300,sh000688,bj899050', { headers: { Referer: 'https://gu.qq.com/' }, charset: 'GBK', timeout: 10000 });
          if (r.ok) list = parseTencentIndices(r.body);
          if (list.length >= 3) { tencentFallback = true; return list; }
        } catch (e) { /* ignore */ }
        try {
          const r = await nativeFetch('https://hq.sinajs.cn/list=s_sh000001,s_sz399001,s_sz399006,s_sh000300,s_sh000688,s_bj899050', { headers: { Referer: 'https://finance.sina.com.cn/' }, charset: 'GBK', timeout: 10000 });
          if (r.ok) list = parseSinaIndices(r.body);
          if (list.length >= 3) { sinaFallback = true; return list; }
        } catch (e) { /* ignore */ }
        return [];
      })();
    }
    const dp = String(tradeDate || today).replace(/-/g, '');
    const poolBase = EM_POOL + 'ZTPool' + POOL_QUERY + 'fbt%3Aasc&date=' + dp;
    const poolHeaders = { Referer: 'https://quote.eastmoney.com/' };
    const [fbRes, poolZt, poolDt, fenbuRes] = await Promise.all([
      fallbackIndicesPromise || Promise.resolve(null),
      nativeFetch(poolBase, { headers: poolHeaders, charset: 'UTF-8', timeout: 10000 }).catch(function () { return { ok: false }; }),
      nativeFetch(EM_POOL + 'DTPool' + POOL_QUERY + 'fund%3Aasc&date=' + dp, { headers: poolHeaders, charset: 'UTF-8', timeout: 10000 }).catch(function () { return { ok: false }; }),
      nativeFetch(EM_POOL + 'ZDFenBu?ut=7eea3edcaed734bea9cbfc24409ed989&dpt=wz.ztzt&date=' + dp, { headers: poolHeaders, charset: 'UTF-8', timeout: 10000 }).catch(function () { return { ok: false }; })
    ]);

    if (degraded) {
      if (Array.isArray(fbRes) && fbRes.length >= 3) {
        indices = fbRes;
        coreOk = true;
      } else {
        warn('指数行情获取失败');
      }
    } else {
      // 取东财板块（口径同桌面 BuildFundsFromConfig）
      const pGrid = num(bp['BK0457']);
      const pMetal = meanFinite(num(bp['BK1027']), num(bp['BK1287']), num(bp['BK1015']));
      const pGold = num(bp['BK0732']);
      const pRare = num(bp['BK1027']);
      const pElec = meanFinite(num(bp['BK1036']), num(bp['BK0459']), num(bp['BK1037']), num(bp['BK1038']));
      const pChem = meanFinite(num(bp['BK1019']), num(bp['BK0538']), num(bp['BK0471']));
      const pTech = meanFinite(num(bp['BK1036']), num(bp['BK1237']), num(bp['BK0737']), num(bp['BK0448']));
      bp = { grid: pGrid, metal: pMetal, gold: pGold, rare: pRare, elec: pElec, chem: pChem, tech: pTech };
    }
    if (degraded || (!finite(bp.grid) && !finite(bp.metal) && !finite(bp.gold))) {
      // 东财板块不可用或缺失：新浪行业/概念近似映射（仅尝试一次）
      try {
        const [hyR, conR] = await Promise.all([
          nativeFetch('https://vip.stock.finance.sina.com.cn/q/view/newSinaHy.php', { headers: { Referer: 'https://finance.sina.com.cn/' }, charset: 'GBK', timeout: 10000 }),
          nativeFetch('https://vip.stock.finance.sina.com.cn/q/view/newFLJK.php?param=class', { headers: { Referer: 'https://finance.sina.com.cn/' }, charset: 'GBK', timeout: 10000 })
        ]);
        if (hyR.ok && conR.ok) {
          const b = parseBoardsFromSina(hyR.body, conR.body);
          if (b.ok) {
            bp = { grid: b.grid, metal: b.metal, gold: b.gold, rare: b.rare, elec: b.elec, chem: b.chem, tech: b.tech };
          }
        }
      } catch (e) { warn('板块兜底失败'); }
    }

    let shPrice = NaN, shPct = NaN, hs300Price = NaN, hs300Pct = NaN, amount = 0;
    let upFromIndices = 0, downFromIndices = 0;
    for (let i = 0; i < indices.length; i++) {
      const r = indices[i];
      if (r.code === '000001') { shPrice = r.price; shPct = r.pct; if (finite(r.amount)) amount += r.amount; }
      else if (r.code === '399001') { if (finite(r.amount)) amount += r.amount; }
      else if (r.code === '000300') { hs300Price = r.price; hs300Pct = r.pct; }
      if (finite(r.up)) upFromIndices += r.up;
      if (finite(r.down)) downFromIndices += r.down;
    }
    if (!finite(shF62) || !finite(szF62)) {
      try {
        const [f1, f2] = await Promise.all([
          nativeFetch('https://push2.eastmoney.com/api/qt/stock/fflow/kline/get?lmt=0&klt=1&fields1=f1,f2,f3,f7&fields2=f51,f52,f53,f54,f55,f56,f57,f58,f59,f60,f61,f62,f63,f64,f65&secid=1.000001', { headers: poolHeaders, charset: 'UTF-8', timeout: 10000 }),
          nativeFetch('https://push2.eastmoney.com/api/qt/stock/fflow/kline/get?lmt=0&klt=1&fields1=f1,f2,f3,f7&fields2=f51,f52,f53,f54,f55,f56,f57,f58,f59,f60,f61,f62,f63,f64,f65&secid=0.399001', { headers: poolHeaders, charset: 'UTF-8', timeout: 10000 })
        ]);
        if (f1.ok && f2.ok) {
          const a1 = JSON.parse(f1.body).data.klines, a2 = JSON.parse(f2.body).data.klines;
          if (a1 && a1.length && a2 && a2.length) {
            const p1 = String(a1[a1.length - 1]).split(','), p2 = String(a2[a2.length - 1]).split(',');
            const v1 = num(p1[1]), v2 = num(p2[1]);
            if (finite(v1) && finite(v2)) emMainFlow = (v1 + v2) / 1e8;
          }
        }
      } catch (e) { /* ignore */ }
    } else {
      emMainFlow = (shF62 + szF62) / 1e8;
    }

    // 涨跌停池 + 分布
    let ztTC = NaN, dtTC = NaN, fbUp = NaN, fbDown = NaN, fbZt = NaN, fbDt = NaN;
    try { if (poolZt.ok) ztTC = num((((JSON.parse(poolZt.body) || {}).data) || {}).tc); } catch (e) { /* ignore */ }
    try { if (poolDt.ok) dtTC = num((((JSON.parse(poolDt.body) || {}).data) || {}).tc); } catch (e) { /* ignore */ }
    try {
      if (fenbuRes.ok) {
        const dataObj = (JSON.parse(fenbuRes.body) || {}).data || {};
        const fenbu = dataObj.fenbu;
        const buckets = [];
        // 东财 ZDFenBu 的 fenbu 实际是 [{'-1':1005},{'-10':4},...] 数组，也兼容对象格式
        if (Array.isArray(fenbu)) {
          fenbu.forEach(function (seg) {
            if (seg && typeof seg === 'object') Object.keys(seg).forEach(function (k) { buckets.push([k, seg[k]]); });
          });
        } else if (fenbu && typeof fenbu === 'object') {
          Object.keys(fenbu).forEach(function (k) { buckets.push([k, fenbu[k]]); });
        }
        let upFB = 0, downFB = 0;
        buckets.forEach(function (pair) {
          const n = parseInt(pair[0], 10); const cnt = num(pair[1]);
          if (!Number.isFinite(n) || !finite(cnt)) return;
          if (n > 0) upFB += cnt; else if (n < 0) downFB += cnt;
          if (n === 11) fbZt = cnt;
          if (n === -11) fbDt = cnt;
        });
        if (upFB + downFB > 0) { fbUp = upFB; fbDown = downFB; }
      }
    } catch (e) { /* ignore */ }
    let zt = finite(ztTC) ? ztTC : (finite(fbZt) ? fbZt : NaN);
    let dt = finite(dtTC) ? dtTC : (finite(fbDt) ? fbDt : NaN);
    if (!finite(zt) || !finite(dt)) {
      if (!poolZt.ok) warn('涨停池:获取失败');
      if (!poolDt.ok) warn('跌停池:获取失败');
    }
    const up = finite(fbUp) ? fbUp : (upFromIndices > 0 ? upFromIndices : NaN);
    const down = finite(fbDown) ? fbDown : (downFromIndices > 0 ? downFromIndices : NaN);

    const ndxPct = ndxRes.ok ? parseNdxSina(ndxRes.body) : NaN;
    if (!finite(ndxPct)) warn('纳指:获取失败');

    // 阶段 3：持仓 ETF 报价
    const holdings = Array.isArray(config.holdings) ? config.holdings : [];
    const etfSymbols = [];
    holdings.forEach(function (h) {
      if (!h || valuationTypeOf(h) !== 'etf') return;
      const c = String(h.etfCode || '').trim();
      if (c.length !== 6) return;
      const sym = (c.charAt(0) === '5' ? 'sh' : 'sz') + c;
      if (etfSymbols.indexOf(sym) < 0) etfSymbols.push(sym);
    });
    const etfPct = {};
    if (etfSymbols.length) {
      try {
        const r = await nativeFetch('https://qt.gtimg.cn/q=' + etfSymbols.join(','), { headers: { Referer: 'https://gu.qq.com/' }, charset: 'GBK', timeout: 10000 });
        if (r.ok) {
          const map = parseTencentMap(r.body);
          etfSymbols.forEach(function (sym) {
            const q = parseTencentLine(sym, map[sym]);
            if (q && finite(q.pct)) etfPct[sym] = q.pct;
          });
        }
      } catch (e) { warn('ETF报价:获取失败'); }
    }
    const boards = {
      grid: bp.grid, metal: bp.metal, gold: bp.gold, rare: bp.rare,
      elec: bp.elec, chem: bp.chem, tech: bp.tech, ndx: ndxPct
    };
    const funds = holdings.map(function (h) {
      const f = {
        code: h.code, name: h.name || '', group: h.group || '', amount: num(h.amount) || 0,
        holdingProfit: num(h.holdingProfit) || 0, yesterdayPnl: num(h.yesterdayPnl) || 0,
        etfCode: h.etfCode || '', etfName: h.etfName || '', lookthroughCode: h.lookthroughCode || '',
        indexName: h.indexName || '', pct: NaN, basis: '', quoteKind: '', todayPnl: NaN
      };
      const vt = valuationTypeOf(h);
      f.valuationType = vt;
      if (vt === 'ndx') {
        f.pct = ndxPct; f.basis = '纳指100'; f.quoteKind = '指数';
      } else if (vt === 'etf') {
        const c = String(h.etfCode || '').trim();
        const sym = c.length === 6 ? ((c.charAt(0) === '5' ? 'sh' : 'sz') + c) : '';
        f.pct = sym && finite(etfPct[sym]) ? etfPct[sym] : NaN;
        f.basis = '场内ETF'; f.quoteKind = '场内ETF';
      } else if (vt === 'board') {
        const bv = boards[String(h.valuationBoard || '')];
        f.pct = finite(bv) ? bv : NaN;
        f.basis = String(h.valuationName || '板块均值'); f.quoteKind = '板块估算';
      } else {
        f.pct = NaN; f.basis = '不估值'; f.quoteKind = '不估值';
      }
      f.todayPnl = finite(f.pct) ? f.amount * f.pct / 100 : NaN;
      return f;
    });

    // 阶段 4：持仓代理 K 线（≥60 根覆盖审计 + 短线止损止盈 + 买入入场/RR）
    const klines = {};
    await Promise.all(holdings.map(async function (h) {
      const px = resolveProxy(h);
      if (!px) { klines[h.code] = { ok: false, bars: 0, error: '未配置跟踪 ETF/代理', proxyCode: '', proxyLabel: '' }; return; }
      const cached = klineMem[px.sym];
      if (cached && Date.now() - cached.at < KLINE_TTL_MS) {
        klines[h.code] = Object.assign({}, cached.data, { proxyCode: px.code, proxyLabel: px.label });
        return;
      }
      try {
        const res = await Promise.race([
          fetchKline(px.secid, px.sina, px.sym),
          new Promise(function (resolve) { setTimeout(function () { resolve({ bars: [], source: 'none', error: 'K线请求超时' }); }, 6000); })
        ]);
        const bars = (res && res.bars) || [];
        const tech = analyzeBars(bars);
        const data = {
          ok: !!(tech && tech.ok && bars.length >= 60), bars: bars.length,
          source: (res && res.source) || 'none', tech: tech && tech.ok ? tech : null,
          error: tech && tech.ok ? (bars.length >= 60 ? '' : '代理K线仅 ' + bars.length + ' 根（需≥60）') : ((tech && tech.error) || (res && res.error) || 'K线获取失败')
        };
        if (data.tech) klineMem[px.sym] = { at: Date.now(), data: data };
        klines[h.code] = Object.assign({}, data, { proxyCode: px.code, proxyLabel: px.label });
      } catch (e) {
        klines[h.code] = { ok: false, bars: 0, error: 'K线获取失败', proxyCode: px.code, proxyLabel: px.label };
      }
    }));
    // v4：沪深300基准 K 线，用于卫星仓 20 日相对强弱（RS>0）校验；不作为持仓审计覆盖计数
    try {
      const bTech = analyzeBars(hsK && hsK.bars);
      const bOk = !!(bTech && bTech.ok && hsK && hsK.bars && hsK.bars.length > 20);
      klines['__bench_hs300'] = {
        ok: bOk, bars: (hsK && hsK.bars) ? hsK.bars.length : 0,
        source: (hsK && hsK.source) || 'none', tech: bOk ? bTech : null,
        error: bOk ? '' : '沪深300基准K线不足（需>20根）'
      };
    } catch (e) {
      klines['__bench_hs300'] = { ok: false, bars: 0, source: 'none', tech: null, error: '沪深300基准K线计算失败' };
    }
    let fundsTotal = 0, fundsTodayPnl = 0, fundsProfit = 0, fundsYesterdayPnl = 0;
    funds.forEach(function (f) {
      if (f.amount <= 0) return;
      fundsTotal += f.amount;
      if (finite(f.todayPnl)) fundsTodayPnl += f.todayPnl;
      fundsProfit += f.holdingProfit;
      fundsYesterdayPnl += f.yesterdayPnl;
    });

    // 量能预估
    const tradingDay = isTradingDay(now);
    const el = elapsedTradingMinutes(now);
    let estAmount = amount;
    if (tradingDay && el >= 240) estAmount = amount;
    else if (tradingDay && el > 0) estAmount = amount * 240 / el;
    else estAmount = amount;

    // 评分卡 v2（与桌面 QuantPivot v3.4 同口径）
    let missingCount = 0; const missingNames = [];
    let trend = 12;
    if (finite(klineMetrics.ma20) && finite(klineMetrics.hsMa20) && finite(shPrice) && finite(hs300Price)) {
      const shAbove = shPrice > klineMetrics.ma20;
      const hsAbove = hs300Price > klineMetrics.hsMa20;
      trend = shAbove && hsAbove ? 25 : (shAbove || hsAbove ? 12 : 0);
    } else { missingCount++; missingNames.push('趋势'); }
    let vol = 12;
    const targetAmount = num(config.targetAmount) || 0;
    if (finite(klineMetrics.avg5Amount) && klineMetrics.avg5Amount > 0 && estAmount > 0) {
      const ratio = estAmount / klineMetrics.avg5Amount;
      vol = ratio >= 1.10 ? 25 : (ratio >= 0.90 ? 12 : 0);
    } else if (estAmount > 0 && targetAmount > 0) {
      const ratio = estAmount / targetAmount;
      vol = ratio >= 1.10 ? 25 : (ratio >= 0.90 ? 12 : 0);
    } else { missingCount++; missingNames.push('量能'); }
    let breadth = 10;
    const totB = (finite(up) ? up : 0) + (finite(down) ? down : 0);
    const upRatio = totB > 0 ? up / totB : NaN;
    if (finite(upRatio)) {
      breadth = upRatio > 0.60 ? 20 : (upRatio >= 0.40 ? 10 : 0);
    } else { missingCount++; missingNames.push('赚钱'); }
    let mood = 8;
    if (finite(zt) && finite(dt)) {
      if (zt >= 50 && dt <= 8) mood = 15;
      else if ((zt >= 25 && zt < 50) || (dt > 8 && dt <= 25)) mood = 8;
      else mood = 0;
    } else { missingCount++; missingNames.push('情绪'); }
    let validLines = 0, upLines = 0;
    const lineVals = [bp.grid, bp.metal, bp.gold, ndxPct];
    lineVals.forEach(function (v) { if (finite(v)) { validLines++; if (v > 0) upLines++; } });
    let lines = 8;
    if (validLines >= 3) lines = upLines >= 3 ? 15 : (upLines === 2 ? 8 : 0);
    else if (validLines === 2) lines = upLines === 2 ? 8 : 0;
    if (validLines < 4) { missingCount++; missingNames.push('四线'); }
    const newsBias = finite(num(config.newsBias)) ? num(config.newsBias) : 0;
    const scTotal = trend + vol + breadth + mood + lines + newsBias;
    const band = scTotal >= 70 ? '进攻' : (scTotal >= 50 ? '中性' : '防守');
    const dataComplete = Math.max(0, 5 - missingCount);
    const dataMissing = missingNames.join('、');

    let phase = phaseOf(now);
    if (!isTradingDay(now) && (phase === '交易中' || phase === '已收盘')) phase = '休市';

    let sourceSummary = '东财/新浪';
    const warnList = [];
    warnings.forEach(function (w) {
      const t = String(w || '').trim();
      if (!t || t.indexOf('东财限流：') === 0) return;
      if (warnList.indexOf(t) < 0) warnList.push(t);
    });
    let finalWarnings = warnList.join('; ');
    if (degraded) {
      sourceSummary = tencentFallback ? '腾讯/新浪' : (sinaFallback ? '新浪实时/新浪行业' : '降级快照');
      finalWarnings = (tencentFallback ? '东财限流：指数=腾讯兜底，板块=新浪行业映射(近似)' : '东财限流：指数=新浪实时，板块=新浪行业映射(近似)') +
        (finalWarnings ? '; ' + finalWarnings : '');
    }

    return {
      time: timeStr(now),
      tradeDate: tradeDate,
      phaseDate: today,
      phase: phase,
      tradingDay: tradingDay,
      indices: indices,
      up: finite(up) ? up : null,
      down: finite(down) ? down : null,
      zt: finite(zt) ? zt : null,
      dt: finite(dt) ? dt : null,
      amount: finite(amount) ? amount : null,
      estAmount: finite(estAmount) ? estAmount : null,
      avg5Amount: finite(klineMetrics.avg5Amount) ? klineMetrics.avg5Amount : null,
      mainFlow: finite(emMainFlow) ? emMainFlow : null,
      shPrice: finite(shPrice) ? shPrice : null,
      shPct: finite(shPct) ? shPct : null,
      hs300Price: finite(hs300Price) ? hs300Price : null,
      hs300Pct: finite(hs300Pct) ? hs300Pct : null,
      prevLow: finite(klineMetrics.prevLow) ? klineMetrics.prevLow : null,
      ma20: finite(klineMetrics.ma20) ? klineMetrics.ma20 : null,
      hsMa20: finite(klineMetrics.hsMa20) ? klineMetrics.hsMa20 : null,
      ndxPct: finite(ndxPct) ? ndxPct : null,
      pctGrid: finite(bp.grid) ? bp.grid : null,
      pctMetal: finite(bp.metal) ? bp.metal : null,
      pctGold: finite(bp.gold) ? bp.gold : null,
      pctNdx: finite(ndxPct) ? ndxPct : null,
      funds: funds,
      klines: klines,
      scTrend: trend, scVol: vol, scBreadth: breadth, scMood: mood, scLines: lines, scNews: newsBias, scTotal: scTotal,
      band: band,
      targetAmount: targetAmount,
      warnings: finalWarnings,
      dataComplete: dataComplete,
      dataMissing: dataMissing,
      sourceSummary: sourceSummary,
      fundsTotal: fundsTotal,
      fundsTodayPnl: fundsTodayPnl,
      fundsProfit: fundsProfit,
      fundsYesterdayPnl: fundsYesterdayPnl,
      holdingsBaseDate: config.holdingsBaseDate || '',
      klineSource: shK.source || 'none',
      fetchedAt: now.getTime()
    };
  }

  // ---------------- v3 plan engine (桌面 v3.4 同口径：K线审计 + 止损止盈矩阵 + 入场/RR/风险预算) ----------------
  function holdingTradingDays(data, code, now) {
    const pf = data.portfolio || {};
    const trades = Array.isArray(pf.trades) ? pf.trades : [];
    const today = dateStr(now);
    let earliest = '';
    trades.forEach(function (t) {
      if (!tradeConfirmed(t) || t.code !== code || t.type !== 'buy') return;
      const d = String(t.date || '');
      if (d && d <= today && (!earliest || d < earliest)) earliest = d;
    });
    if (!earliest) return 0;
    const d0 = parseDateOnly(earliest);
    if (!d0) return 0;
    const h = findFundMeta(data, code) || {};
    const b = trades.filter(function (t) { return tradeConfirmed(t) && t.code === code && t.type === 'buy' && t.date === earliest; })[0];
    const cd = b && parseDateOnly(b.confirmDate) ? parseDateOnly(b.confirmDate) : estimateConfirmDate(h, d0);
    const base = new Date(now.getFullYear(), now.getMonth(), now.getDate());
    return countTradingDays(cd, base);
  }
  function gainPctOf(cur, profit) {
    const cost = cur - profit;
    if (cost <= 0.01) return 0;
    return profit / cost * 100;
  }
  function invalidationRule(role) {
    if (role === 'reversal') return 'ATR 3×宽止损；跌破前60日低点或20日动量转负退出';
    if (role === 'core') return '指数规则/跟踪误差/规模/汇率等逻辑失效才处理；不做价格硬止损';
    if (role === 'value') return '风格漂移、连续两季明显跑输基准、经理变更、规模异常等逻辑失效才处理；不做窄幅价格止损';
    return '收盘跌破MA20且MACD走弱，或自成本回撤10%，或突破后跌回突破点下方8%（取先触发者）';
  }
  function profitRule(role) {
    if (role === 'reversal') return '反弹回到MA20上方后按趋势规则管理；+1R卖1/3（记档，不重复卖）';
    if (role === 'core') return '按目标权重与档位再平衡；不做短期止盈';
    if (role === 'value') return '达到目标估值/目标收益或再平衡卖出';
    return '+1R卖1/3（记档）并把止损移到成本；+2R再卖剩余1/2；剩余跟MA10或高点回撤8%移动止盈';
  }
  function stopDecision(role, tech, barsCount, gainPct, hDays, cfg, tpDoneMask) {
    const d = { action: 'hold', kind: '', sellRatio: 0, tier: 0, reason: '', invalidationRule: invalidationRule(role), profitTargetRule: profitRule(role), confidence: 0.5 };
    const takeProfit = cfg.takeProfitEnabled !== false;
    const tpMask = (tpDoneMask | 0);
    if (!tech || !tech.ok || barsCount < 20) {
      d.action = 'review'; d.reason = '代理K线不足20根，无法执行类型化止损，转人工复核'; return d;
    }
    d.confidence = Math.max(0, Math.min(1, (num(tech.score) || 50) / 100));
    const c = tech.close;
    const draw = tech.drawFromHigh20;
    if (role === 'trend') {
      if (finite(tech.ma20) && c < tech.ma20 && (tech.macdHist < 0 || tech.macdDif < tech.macdDea)) {
        d.action = 'sell'; d.kind = 'stop'; d.sellRatio = 1;
        d.reason = '趋势硬止损：收盘跌破MA20且MACD走弱（收盘 ' + c.toFixed(2) + ' / MA20 ' + tech.ma20.toFixed(2) + '）'; return d;
      }
      if (gainPct <= -10) {
        d.action = 'sell'; d.kind = 'stop'; d.sellRatio = 1;
        d.reason = '趋势硬止损：自成本回撤 ' + gainPct.toFixed(1) + '%（阈值 -10%）'; return d;
      }
      if (takeProfit && gainPct > 0) {
        if (finite(draw) && draw <= -8 && gainPct < 10) {
          d.action = 'sell'; d.kind = 'stop'; d.sellRatio = 1;
          d.reason = '突破失败：较20日高点回撤 ' + Math.abs(draw).toFixed(1) + '%（≥8%）'; return d;
        }
        if (gainPct >= 20 && !(tpMask & 2)) {
          if (tpMask & 1) {
            d.action = 'sell'; d.kind = 'takeProfit'; d.sellRatio = 1 / 2; d.tier = 2;
            d.reason = '+2R 分批止盈：浮盈 ' + gainPct.toFixed(1) + '%，+1R 已记档，卖剩余 1/2'; return d;
          }
          d.action = 'sell'; d.kind = 'takeProfit'; d.sellRatio = 2 / 3; d.tier = 3;
          d.reason = '+2R 跳档分批止盈：浮盈 ' + gainPct.toFixed(1) + '%，未做 +1R，累计卖 2/3（记两档）'; return d;
        }
        if (gainPct >= 10 && !(tpMask & 1)) {
          d.action = 'sell'; d.kind = 'takeProfit'; d.sellRatio = 1 / 3; d.tier = 1;
          d.reason = '+1R 分批止盈：浮盈 ' + gainPct.toFixed(1) + '%，卖 1/3 并记档（+1R 不重复卖）'; return d;
        }
        if ((finite(tech.ma10) && c < tech.ma10) || (finite(draw) && draw <= -8)) {
          d.action = 'sell'; d.kind = 'trailing'; d.sellRatio = 1;
          d.reason = '移动止盈：跌破MA10或自20日高点回撤≥8%'; return d;
        }
      }
      if (hDays >= 20 && gainPct < 3) {
        d.action = 'sell'; d.kind = 'timeStop'; d.sellRatio = 1;
        d.reason = '时间止损：持有约 ' + Math.round(hDays) + ' 个交易日未达 +3%'; return d;
      }
    } else if (role === 'reversal') {
      const atrPct = finite(tech.atrPct) ? tech.atrPct : 3;
      const stopDist = Math.max(6, 3 * atrPct);
      const costBasis = gainPct <= -99.9 ? c * 100 : c / (1 + gainPct / 100);
      const stopPrice = costBasis * (1 - stopDist / 100);
      if (c < stopPrice) {
        d.action = 'sell'; d.kind = 'atrStop'; d.sellRatio = 1;
        d.reason = '反转仓 ATR 3×宽止损（约 ' + stopDist.toFixed(1) + '%）'; return d;
      }
      if ((finite(tech.low60) && c <= tech.low60 * 1.005) || (finite(tech.mom20) && tech.mom20 < 0)) {
        d.action = 'sell'; d.kind = 'stop'; d.sellRatio = 1;
        d.reason = '反转逻辑失效：跌破前60日低点或20日动量转负'; return d;
      }
      if (hDays >= 15 && gainPct < 3) {
        d.action = 'sell'; d.kind = 'timeStop'; d.sellRatio = 1;
        d.reason = '反转仓时间止损：持有约 ' + Math.round(hDays) + ' 个交易日未达 +3%'; return d;
      }
      if (takeProfit && gainPct >= 10 && !(tpMask & 1)) {
        d.action = 'sell'; d.kind = 'takeProfit'; d.sellRatio = 1 / 3; d.tier = 1;
        d.reason = '+1R 分批止盈：浮盈 ' + gainPct.toFixed(1) + '%，卖 1/3 并记档（不重复卖）'; return d;
      }
    } else if (role === 'core') {
      if (gainPct <= -20) { d.action = 'review'; d.reason = '核心仓自成本回撤 ' + gainPct.toFixed(1) + '%（≥20%），仅提示人工复核，不自动割肉'; return d; }
    } else {
      if (gainPct <= -15) { d.action = 'review'; d.reason = '价值/主动仓自成本回撤 ' + gainPct.toFixed(1) + '%（≥15%），仅提示人工复核，不做窄幅价格止损'; return d; }
      if (hDays >= 120 && gainPct < 3) { d.action = 'review'; d.reason = '价值/主动仓持有约6个月未兑现逻辑，检查风格漂移/经理变更/规模/连续跑输基准'; return d; }
    }
    d.reason = '未触发' + roleLabel(role) + '仓止损/止盈纪律';
    return d;
  }
  function evaluateEntry(role, k, buyFeeRate, redeemFeeRate, benchK) {
    const out = { ok: false, reason: '', stopDist: role === 'core' ? 10 : (role === 'value' ? 12 : 10), rr: NaN, confidence: 0.5, detail: '' };
    const feePct = (buyFeeRate + redeemFeeRate) * 100;
    const gapPct = 1.5;
    if (!k || !k.ok || !k.tech || (num(k.bars) || 0) < 60) {
      out.reason = '代理K线历史不足60根，数据覆盖不足，禁止可执行买入'; return out;
    }
    const t = k.tech;
    out.confidence = Math.max(0, Math.min(1, (num(t.score) || 50) / 100));
    const c = t.close;
    const atrPct = finite(t.atrPct) ? t.atrPct : 2.0;
    const ext20Pct = finite(t.ma20) && t.ma20 > 0 ? (c / t.ma20 - 1) * 100 : NaN;
    const benchTech = benchK && benchK.ok ? benchK.tech : null;
    const satellite = role === 'trend' || role === 'reversal';
    let rs20 = NaN;
    if (satellite) {
      if (!benchTech || !finite(benchTech.mom20) || !finite(t.mom20)) {
        out.reason = '沪深300基准K线不足，无法验证20日相对强弱；卫星仓（趋势/反转）暂不允许买入'; return out;
      }
      rs20 = t.mom20 - benchTech.mom20;
      if (!(rs20 > 0)) {
        out.reason = '20日相对沪深300超额 ' + rs20.toFixed(2) + '% ≤ 0，弱势基金不买（卫星仓要求相对强弱为正）'; return out;
      }
    }
    if (finite(ext20Pct) && ext20Pct > 8.0) {
      out.reason = '现价高于MA20 ' + ext20Pct.toFixed(1) + '%（>8%），不追涨'; return out;
    }
    if (role === 'core' || role === 'value') {
      if (!finite(t.ma60) || c < t.ma60) {
        out.reason = (role === 'core' ? '核心' : '价值') + '仓只做再平衡：代理收盘 ' + c.toFixed(2) + ' 低于 MA60 ' + (finite(t.ma60) ? t.ma60.toFixed(2) : '—') + '，不补仓';
        return out;
      }
      out.ok = true; out.rr = NaN; out.detail = '收盘≥MA60，按目标权重与档位再平衡；偏离MA20 ' + (finite(ext20Pct) ? ext20Pct.toFixed(1) + '%' : '—') + '（≤8%，不追涨）'; return out;
    }
    if (role === 'reversal') {
      const ma60FlatUp = !finite(t.ma60Prev) || t.ma60 >= t.ma60Prev * 0.998;
      const notNewLow = finite(t.low60) && c > t.low60 * 1.03;
      const aboveSupport = finite(t.ma20) && c >= t.ma20 * 0.95;
      if (!ma60FlatUp) { out.reason = '反转策略要求 MA60 走平/向上（当前仍在下行），不抄底'; return out; }
      if (!notNewLow) { out.reason = '反转策略要求不再创新低（现价需高于前60日低点3%以上）'; return out; }
      if (!aboveSupport) { out.reason = '反转策略要求回到 MA20×0.95 以上'; return out; }
      out.stopDist = Math.max(6, 3 * atrPct);
      const potential = Math.max(t.high60 > c ? (t.high60 / c - 1) * 100 : 0, 2 * atrPct) - feePct;
      out.rr = potential / Math.max(0.01, out.stopDist + feePct + gapPct);
      out.detail = 'MA60走平/向上、未创新低且回到MA20×0.95上方；20日RS +' + rs20.toFixed(1) + '% vs 沪深300；ATR=' + atrPct.toFixed(1) + '%';
      out.ok = true; return out;
    }
    // trend
    out.stopDist = 10;
    const aboveMa20 = finite(t.ma20) && c > t.ma20;
    const ma20FlatUp = !finite(t.ma20Prev) || t.ma20 >= t.ma20Prev * 0.998;
    const macdOk = t.macdDif >= t.macdDea || t.macdHist > 0;
    if (!aboveMa20) { out.reason = '趋势策略要求收盘站上 MA20（当前 ' + c.toFixed(2) + ' / MA20 ' + (finite(t.ma20) ? t.ma20.toFixed(2) : '—') + '）'; return out; }
    if (!ma20FlatUp) { out.reason = '趋势策略要求 MA20 走平/上行，当前仍在下行'; return out; }
    if (!finite(t.mom20) || t.mom20 <= 0) { out.reason = '20日动量为负，不利买入'; return out; }
    if (finite(t.rsi14) && t.rsi14 > 75) { out.reason = 'RSI14 ' + t.rsi14.toFixed(1) + ' > 75 超买，不追涨'; return out; }
    if (!macdOk) { out.reason = 'MACD 死叉（DIF<DEA 且绿柱），趋势未确认'; return out; }
    const upRoom = t.high60 > c ? (t.high60 / c - 1) * 100 : 0;
    const potentialTrend = Math.max(upRoom, 2 * atrPct) - feePct;
    out.rr = potentialTrend / Math.max(0.01, out.stopDist + feePct + gapPct);
    out.detail = '站上MA20、MA20走平/上行、20日动量 ' + t.mom20.toFixed(1) + '%，20日RS +' + rs20.toFixed(1) + '% vs 沪深300，RSI ' + (finite(t.rsi14) ? t.rsi14.toFixed(1) : '—') + '，MACD 未死叉';
    out.ok = true; return out;
  }

  // ---------------- v4 辅助：档位两日确认 / 跨日分批 / 风控闸门 ----------------
  function validBand(b) { return b === '进攻' || b === '中性' || b === '防守'; }
  function bandRank(b) { return b === '进攻' ? 2 : (b === '防守' ? 0 : 1); }
  function scoreCoverageOf(ctx) {
    if (!ctx) return 100.0;
    if (finite(ctx.scoreCoverage) && ctx.scoreCoverage > 0.01) return Math.max(0, Math.min(100, ctx.scoreCoverage));
    if (ctx.hasSnapshot) return Math.max(0, Math.min(100, (num(ctx.dataComplete) || 0) * 20.0));
    return 0;
  }
  function resolveConfirmedBand(cfg, rawBand, ctx, now) {
    let note = '';
    let gate = validBand(rawBand) ? rawBand : '中性';
    if (!cfg) return { band: gate, note: note };
    const coverage = scoreCoverageOf(ctx);
    let covNote = '';
    if (coverage < 40.0 - 1e-9) {
      gate = '防守';
      covNote = '评分数据覆盖 ' + coverage.toFixed(0) + '% <40%，强制防守';
    } else if (coverage < 60.0 - 1e-9 && bandRank(gate) > 1) {
      gate = '中性';
      covNote = '评分数据覆盖 ' + coverage.toFixed(0) + '% <60%，不得进攻，最高中性';
    }
    if (!ctx || !ctx.hasSnapshot) { return { band: gate, note: covNote }; }
    const today = dateStr(now);
    let stable = validBand(cfg.stableBand) ? cfg.stableBand : '';
    if (stable === '') {
      cfg.stableBand = gate; cfg.pendingBand = ''; cfg.pendingBandDays = 0; cfg.pendingBandDate = '';
      note = covNote.length ? covNote + '；首次确认档位：' + gate + '（评分 ' + ctx.scTotal + '）' : ('首次确认档位：' + gate + '（评分 ' + ctx.scTotal + '）');
      return { band: gate, note: note };
    }
    const trendHardCap = coverage >= 60.0 - 1e-9 && gate === '中性' && ctx.scTotal >= 70.0;
    const capNote = covNote.length ? covNote : (trendHardCap ? '趋势总闸：档位最高中性' : '');
    let hardDown = false;
    if (coverage < 40.0 - 1e-9 && bandRank(stable) > 0) { stable = '防守'; hardDown = true; }
    else if (coverage < 60.0 - 1e-9 && bandRank(stable) > 1) { stable = '中性'; hardDown = true; }
    else if (trendHardCap && bandRank(stable) > 1) { stable = '中性'; hardDown = true; }
    if (hardDown) {
      cfg.stableBand = stable; cfg.pendingBand = ''; cfg.pendingBandDays = 0; cfg.pendingBandDate = '';
      const hardNote = covNote.length ? covNote : '趋势总闸/数据约束：档位最高中性，进攻立即降为中性';
      return { band: stable, note: hardNote + '；当前按' + stable + '执行' };
    }
    if (gate === stable) {
      if (cfg.pendingBand !== '' || (num(cfg.pendingBandDays) || 0) !== 0) { cfg.pendingBand = ''; cfg.pendingBandDays = 0; cfg.pendingBandDate = ''; }
      return { band: stable, note: capNote.length ? capNote + '；当前按' + stable + '执行' : '' };
    }
    let desired = '';
    if (stable === '进攻') { if (ctx.scTotal < 70) desired = '中性'; }
    else if (stable === '中性') { if (ctx.scTotal >= 75) desired = '进攻'; else if (ctx.scTotal < 50) desired = '防守'; }
    else if (stable === '防守') { if (ctx.scTotal >= 55) desired = '中性'; }
    if (desired !== '' && bandRank(desired) > bandRank(gate) && bandRank(desired) > bandRank(stable))
      desired = bandRank(gate) > bandRank(stable) ? gate : '';
    if (desired === stable) desired = '';
    if (desired === '') {
      if (cfg.pendingBand !== '' || (num(cfg.pendingBandDays) || 0) !== 0) { cfg.pendingBand = ''; cfg.pendingBandDays = 0; cfg.pendingBandDate = ''; }
      return { band: stable, note: capNote.length ? capNote + '；暂按' + stable + '执行' : '' };
    }
    if (cfg.pendingBand === desired) {
      if (cfg.pendingBandDate !== today) { cfg.pendingBandDays = Math.max(1, num(cfg.pendingBandDays) || 0) + 1; cfg.pendingBandDate = today; }
    } else {
      cfg.pendingBand = desired; cfg.pendingBandDays = 1; cfg.pendingBandDate = today;
    }
    if ((num(cfg.pendingBandDays) || 0) >= 2) {
      const old = stable;
      cfg.stableBand = desired; cfg.pendingBand = ''; cfg.pendingBandDays = 0; cfg.pendingBandDate = '';
      note = (capNote.length ? capNote + '；' : '') + '两日确认：' + old + '→' + desired + '（评分 ' + ctx.scTotal + '，覆盖 ' + coverage.toFixed(0) + '%）';
      return { band: desired, note: note };
    }
    const pend = '档位确认中：' + stable + '→' + desired + '（第 ' + (num(cfg.pendingBandDays) || 0) + '/2 个交易日，评分 ' + ctx.scTotal + '），暂按' + stable + '执行';
    return { band: stable, note: capNote.length ? capNote + '；' + pend : pend };
  }
  function batchClampDays(d) { return Math.max(1, Math.min(10, Math.round(num(d) || 1))); }
  function fixedDaysFromPct(pct) {
    if (!(pct > 0) || pct > 100) pct = 33;
    return batchClampDays(Math.floor(100.0 / pct + 0.5));
  }
  function chooseAutoDays(gap, totalAssets) {
    if (totalAssets <= 0.005 || gap <= 0.01) return 1;
    const pct = gap / totalAssets * 100.0;
    if (pct <= 3.0) return 1;
    if (pct <= 10.0) return 2;
    return 3;
  }
  function batchModeDays(cfg, totalAssets, gap) {
    const mode = (!cfg || !cfg.batchMode) ? 'auto' : String(cfg.batchMode).trim().toLowerCase();
    if (mode === 'once') return 1;
    if (mode === 'fixed') return batchClampDays((num(cfg.batchFixedDays) || 0) > 0 ? num(cfg.batchFixedDays) : fixedDaysFromPct(num(cfg.dailyBuyPct)));
    if (totalAssets <= 0.005) return 3;
    return chooseAutoDays(gap, totalAssets);
  }
  function resolveBatch(cfg, now, totalAssets, gap) {
    if (!cfg) cfg = {};
    const bi = { days: 1, day: 1, remainDays: 1, startDate: '', mode: 'auto', pct: 100, gapRatioPct: 0, totalGap: 0, totalAssets: 0, changed: false };
    bi.mode = !cfg.batchMode ? 'auto' : String(cfg.batchMode).trim().toLowerCase();
    if (bi.mode !== 'once' && bi.mode !== 'fixed') bi.mode = 'auto';
    bi.totalAssets = Math.max(0, totalAssets || 0);
    bi.totalGap = Math.max(0, gap || 0);
    bi.gapRatioPct = totalAssets > 0.005 ? Math.max(0, gap || 0) / totalAssets * 100.0 : 0;
    const today = dateStr(now);
    const todayDate = parseDateOnly(today) || new Date(now.getFullYear(), now.getMonth(), now.getDate());
    const oldStart = cfg.batchStartDate == null ? '' : String(cfg.batchStartDate);
    const oldPlanned = Math.round(num(cfg.batchPlannedDays) || 0);
    if ((gap || 0) <= 0.01 && totalAssets > 0.005) {
      bi.days = 1; bi.day = 1; bi.remainDays = 1; bi.pct = 100.0; bi.startDate = '';
      if (cfg.batchStartDate !== '') { cfg.batchStartDate = ''; bi.changed = true; }
      if ((num(cfg.batchPlannedDays) || 0) !== 0) { cfg.batchPlannedDays = 0; bi.changed = true; }
      return bi;
    }
    let start = todayDate;
    const parsedStart = oldStart ? parseDateOnly(oldStart) : null;
    const validStart = !!parsedStart;
    if (validStart) start = parsedStart;
    const elapsed = validStart ? Math.max(0, countTradingDays(start, todayDate)) : 0;
    let planned = (oldPlanned >= 1 && oldPlanned <= 10) ? oldPlanned : 0;
    const expired = validStart && planned > 0 && elapsed >= planned;
    const needStart = !validStart || planned <= 0 || expired || (gap || 0) <= 0.01;
    if (needStart) {
      const days = batchModeDays(cfg, totalAssets, gap || 0);
      start = todayDate; planned = days;
      if (oldStart !== today) bi.changed = true;
      if (oldPlanned !== planned) bi.changed = true;
      cfg.batchStartDate = today;
      cfg.batchPlannedDays = planned;
    }
    if (planned <= 0) planned = batchModeDays(cfg, totalAssets, gap || 0);
    bi.days = batchClampDays(planned);
    bi.startDate = dateStr(start);
    bi.day = Math.min(bi.days, elapsed + 1);
    bi.remainDays = Math.max(1, bi.days - bi.day + 1);
    bi.pct = 100.0 / bi.days;
    return bi;
  }
  function batchModeLabel(cfg) {
    const m = !cfg.batchMode ? 'auto' : String(cfg.batchMode).trim().toLowerCase();
    if (m === 'once') return '一次性';
    if (m === 'fixed') return '固定' + (Math.round(num(cfg.batchFixedDays)) || 1) + '日';
    return '自动';
  }
  function buildBuyBudgetV4(cash, holdings, targetEquity, targetCash, cfg, drawdownPct, dailyPnlPct, weeklyPnlPct, monthlyPnlPct, circuitActive, batchRemainDays) {
    if (!cfg) cfg = {};
    if (cash < 0) cash = 0;
    const gap = Math.max(0, targetEquity - holdings);
    let b = (finite(targetCash) && targetCash >= 0) ? Math.max(0, Math.min(cash - targetCash, gap)) : Math.min(cash, gap);
    b = b / Math.max(1, batchRemainDays || 1);
    if (finite(drawdownPct)) {
      if (drawdownPct >= 15.0) b = 0;
      else if (drawdownPct >= 10.0) b = 0;
      else if (drawdownPct >= 5.0) b *= 0.5;
    }
    if (circuitActive) b = 0;
    if (finite(dailyPnlPct) && dailyPnlPct <= -(num(cfg.dailyLossLimitPct) || 0.02) * 100.0) b = 0;
    if (finite(weeklyPnlPct) && weeklyPnlPct <= -(num(cfg.weeklyLossLimitPct) || 0.05) * 100.0) b *= 0.5;
    if (finite(monthlyPnlPct) && monthlyPnlPct <= -(num(cfg.monthlyLossLimitPct) || 0.10) * 100.0) b = 0;
    return Math.round(Math.max(0, b) * 100) / 100;
  }

  function buildPlan(snapshot, data, now) {
    now = now || beijingNow();
    data = data || {};
    const cfg = data.config || {};
    const planObj = (data.plan && typeof data.plan === 'object') ? data.plan : {};
    let planBeforeNorm = '';
    try { planBeforeNorm = JSON.stringify(planObj); } catch (e) { planBeforeNorm = ''; }
    if (window.QPLedger && typeof window.QPLedger.normalizePlan === 'function') window.QPLedger.normalizePlan(planObj);
    let normalizeChanged = false;
    try { normalizeChanged = planBeforeNorm !== '' && JSON.stringify(planObj) !== planBeforeNorm; } catch (e) { normalizeChanged = false; }
    data.plan = planObj;
    const pcfg = planObj;
    if (pcfg.configVersion == null) pcfg.configVersion = 4;
    if (!pcfg.cashMode) pcfg.cashMode = 'custom';
    if (!pcfg.batchMode) pcfg.batchMode = 'auto';
    if (!pcfg.rebalanceSellStart || typeof pcfg.rebalanceSellStart !== 'object') pcfg.rebalanceSellStart = {};

    pcfg.cash = Math.max(0, num(pcfg.cash) || 0);
    pcfg.minCashReserve = Math.max(0, finite(num(pcfg.minCashReserve)) ? num(pcfg.minCashReserve) : 0);
    const rawDailyBuyPct = num(pcfg.dailyBuyPct);
    pcfg.dailyBuyPct = (finite(rawDailyBuyPct) && rawDailyBuyPct > 0 && rawDailyBuyPct <= 100) ? rawDailyBuyPct : 33;
    pcfg.band = finite(num(pcfg.band)) && num(pcfg.band) > 0 ? num(pcfg.band) : 3;
    pcfg.coreBand = finite(num(pcfg.coreBand)) && num(pcfg.coreBand) > 0 ? num(pcfg.coreBand) : 5;
    pcfg.minDiff = finite(num(pcfg.minDiff)) ? num(pcfg.minDiff) : 200;
    pcfg.minTrade = finite(num(pcfg.minTrade)) && num(pcfg.minTrade) > 0 ? num(pcfg.minTrade) : 100;
    pcfg.minRedeemAmount = Math.max(0, finite(num(pcfg.minRedeemAmount)) ? num(pcfg.minRedeemAmount) : 1);
    pcfg.maxOrders = Math.max(1, Math.round(num(pcfg.maxOrders) || 4));
    pcfg.feeGuardDays = Math.max(0, Math.round(num(pcfg.feeGuardDays) || 0));
    pcfg.defenseNoBuy = pcfg.defenseNoBuy !== false;
    pcfg.takeProfitEnabled = pcfg.takeProfitEnabled !== false;
    pcfg.enableShortTerm = pcfg.enableShortTerm !== false;
    const riskPerTradePct = finite(num(pcfg.riskPerTradePct)) && num(pcfg.riskPerTradePct) > 0 ? num(pcfg.riskPerTradePct) : 0.0075;
    const maxDailyRiskPct = finite(num(pcfg.maxDailyRiskPct)) && num(pcfg.maxDailyRiskPct) > 0 ? num(pcfg.maxDailyRiskPct) : 0.02;
    const clamp01 = function (v) { return Math.max(0, Math.min(1, num(v))); };
    pcfg.cashRatioAttack = clamp01(finite(num(pcfg.cashRatioAttack)) ? num(pcfg.cashRatioAttack) : 0.10);
    pcfg.cashRatioNeutral = clamp01(finite(num(pcfg.cashRatioNeutral)) ? num(pcfg.cashRatioNeutral) : 0.20);
    pcfg.cashRatioDefense = clamp01(finite(num(pcfg.cashRatioDefense)) ? num(pcfg.cashRatioDefense) : 0.35);
    pcfg.coreMaxFundPct = finite(num(pcfg.coreMaxFundPct)) && num(pcfg.coreMaxFundPct) > 0 ? num(pcfg.coreMaxFundPct) : 40;
    pcfg.satMaxFundPct = finite(num(pcfg.satMaxFundPct)) && num(pcfg.satMaxFundPct) > 0 ? num(pcfg.satMaxFundPct) : 20;
    pcfg.maxFundPct = finite(num(pcfg.maxFundPct)) && num(pcfg.maxFundPct) > 0 ? num(pcfg.maxFundPct) : pcfg.coreMaxFundPct;
    pcfg.maxClusterPct = finite(num(pcfg.maxClusterPct)) && num(pcfg.maxClusterPct) > 0 ? num(pcfg.maxClusterPct) : 35;
    pcfg.top2MaxPct = finite(num(pcfg.top2MaxPct)) && num(pcfg.top2MaxPct) > 0 ? num(pcfg.top2MaxPct) : 60;
    pcfg.riskContribMaxPct = finite(num(pcfg.riskContribMaxPct)) && num(pcfg.riskContribMaxPct) > 0 ? num(pcfg.riskContribMaxPct) : 35;
    pcfg.stopCooldownDays = finite(num(pcfg.stopCooldownDays)) && num(pcfg.stopCooldownDays) >= 0 ? Math.round(num(pcfg.stopCooldownDays)) : 5;
    pcfg.rebalanceCooldownDays = finite(num(pcfg.rebalanceCooldownDays)) && num(pcfg.rebalanceCooldownDays) >= 0 ? Math.round(num(pcfg.rebalanceCooldownDays)) : 2;
    const targets = Array.isArray(pcfg.targets) ? pcfg.targets : [];
    const targetOf = function (code) {
      for (let i = 0; i < targets.length; i++) if (targets[i] && targets[i].code === code) return targets[i];
      return null;
    };
    const weightOf = function (code) { const t = targetOf(code); return t ? (num(t.weight) || 0) : 0; };

    const today = dateStr(now);
    const nowStr = dateTimeStr(now);
    const baseDate = new Date(now.getFullYear(), now.getMonth(), now.getDate());
    let planDirty = normalizeChanged;
    const holdings = Array.isArray(cfg.holdings) ? cfg.holdings.filter(function (h) { return h && h.code; }) : [];
    const fundsTotal = holdings.reduce(function (a, h) { return a + (num(h.amount) || 0); }, 0);
    const res = {
      ruleVersion: '4.0', date: today, generatedAt: nowStr,
      band: '中性', bandReason: '', confirmNote: '', targetRatio: 0, cashMode: pcfg.cashMode, batchMode: pcfg.batchMode,
      totalAssets: 0, cash: pcfg.cash, cashRatio: 0, targetCash: 0, targetEquity: 0, currentEquity: fundsTotal, buyTotal: 0, sellTotal: 0,
      executableCount: 0, lockedCount: 0, orders: [], notices: [], blockedOrders: [],
      ok: true, error: '', configError: '', dataStatus: 'FAIL', dataReasons: [], actionable: false, windowStatus: '',
      stale: false, prescheduleCount: 0, reviewCount: 0, buyBudget: 0, equityAfter: 0, riskUsedPct: 0,
      action: 'wait', noTradeReason: '', drawdownPct: NaN, dailyPnlPct: NaN, weeklyPnlPct: NaN, monthlyPnlPct: NaN,
      highWater: NaN, minCashReserve: pcfg.minCashReserve, dailyBuyPct: pcfg.dailyBuyPct, rawBuyBudget: 0, targetWeightSum: 0, budgetBlockReason: '', budgetReduced: false, budgetReduceReason: '',
      circuitBreakerUntil: '', assetPointCount: 0, planMutated: false,
      pendingProceedsNote: '卖出回款未到账前不计入可用现金：普通基金 T+1 确认、到账最迟 T+7 个工作日（股混常见 T+4–T+5）；QDII T+2 确认、到账常见 T+10 内；以销售机构为准',
      auditReasons: [], targetRows: [], klineCoverage: { covered: 0, total: 0 },
      batchDays: 1, batchDay: 1, batchRemainDays: 1, batchStartDate: '', batchRemainingGap: 0, dailyBudgetBase: 0, scoreCoverage: 0
    };
    if (!holdings.length) { res.ok = false; res.error = '暂无持仓，无法生成操作单'; return res; }

    // 待确认买入只占用可用现金，不把仍在途的资产从总资产中扣除（不修改 plan.cash）
    const ledgerCash = pcfg.cash;
    let cashAvailable = ledgerCash;
    if (data.portfolio && Array.isArray(data.portfolio.trades)) {
      let pendingBuy = 0;
      data.portfolio.trades.forEach(function (pt) {
        if (!pt || num(pt.amount) <= 0) return;
        const pst = String(pt.status || 'confirmed').trim().toLowerCase();
        if (pst === 'pending' && String(pt.type || '').toLowerCase() === 'buy') pendingBuy += num(pt.amount);
      });
      if (pendingBuy > 0) {
        const reserved = Math.min(cashAvailable, pendingBuy);
        cashAvailable = Math.max(0, cashAvailable - reserved);
        res.cash = cashAvailable;
        res.notices.push('待确认买入占用现金 ¥' + fmtMoney(pendingBuy) + '，操作单可用现金已按 ¥' + fmtMoney(cashAvailable) + ' 计算');
      }
    }

    // ---- 目标配置校验（与桌面 PlanStore.ValidateConfig 同口径）----
    const autoMode = pcfg.cashMode === 'auto';
    const holdingCodes = {};
    holdings.forEach(function (h) { holdingCodes[h.code] = true; });
    const targetSeen = {};
    const targetProblems = [];
    let targetSum = 0;
    targets.forEach(function (t) {
      if (!t || !t.code) { targetProblems.push('存在空代码的目标项'); return; }
      const code = String(t.code);
      if (targetSeen[code]) targetProblems.push('重复目标：' + code);
      targetSeen[code] = true;
      const w = num(t.weight);
      if (!finite(w) || w < 0) targetProblems.push(code + ' 目标权重无效');
      else targetSum += w;
      if (!holdingCodes[code]) targetProblems.push('目标含非当前持仓基金 ' + code);
    });
    holdings.forEach(function (h) { if (!targetSeen[h.code]) targetProblems.push('持仓 ' + h.code + ' 缺少目标权重'); });
    if (!targets.length) targetProblems.push('尚未设置目标权重');
    else if (autoMode) {
      if (fundsTotal <= 0.01) targetProblems.push('自动配置模式需要至少一只持仓金额大于 0 的基金；当前持仓合计为 0，请改回自定义模式或先录入持仓');
    } else if (Math.abs(targetSum - 100) > 0.05) {
      targetProblems.push('目标权重合计 ' + targetSum.toFixed(2) + '%，需等于 100%');
    }
    const effectiveWeights = {};
    if (autoMode) {
      holdings.forEach(function (h) {
        const cur = Math.max(0, num(h.amount) || 0);
        effectiveWeights[h.code] = fundsTotal > 0.005 ? cur / fundsTotal * 100.0 : 0;
      });
    } else {
      holdings.forEach(function (h) { effectiveWeights[h.code] = weightOf(h.code); });
    }
    let effSum = 0;
    Object.keys(effectiveWeights).forEach(function (c) { effSum += effectiveWeights[c]; });
    res.targetWeightSum = round2(effSum);
    if (targetProblems.length) {
      res.ok = false; res.configError = targetProblems.join('；');
      res.error = '目标配置异常：' + res.configError;
      return res;
    }
    if (!snapshot) {
      res.ok = false; res.error = '暂无行情快照，无法生成操作单';
      res.dataStatus = 'FAIL'; res.dataReasons = ['无行情快照，按防守档处理并暂停可执行买单'];
      res.auditReasons = res.dataReasons.slice(); res.band = '防守'; res.confirmNote = '无行情快照：强制防守';
      res.cashRatio = pcfg.cashRatioDefense; res.targetRatio = Math.max(0, 1 - pcfg.cashRatioDefense);
      return res;
    }

    // ---- 数据审计（与桌面 QpDataGate 同口径） ----
    let level = 'PASS'; let allowBuy = true, allowSell = true; let stale = false;
    const reasons = [];
    const tradeDate = snapshot.tradeDate || '';
    if (tradeDate) {
      if (tradeDate > today) {
        level = 'FAIL'; allowBuy = false; allowSell = false; stale = true;
        reasons.push('行情快照日期晚于当前日期，PIT 防未来数据校验失败');
      } else if (tradeDate !== today) {
        stale = true;
        if (minutesOfDay(now) >= 14 * 60 + 30) {
          level = 'FAIL'; allowBuy = false; allowSell = false;
          reasons.push('行情快照日期 ' + tradeDate + ' 不是今日 ' + today + '，14:30 后未刷新，按数据过期处理');
        } else {
          level = 'WARN'; allowBuy = false;
          reasons.push('盘前旧快照（' + tradeDate + '），仅预演，14:30 后刷新再生成可执行单');
        }
      }
    }
    const scTotal = num(snapshot.scTotal);
    if (!finite(scTotal) || scTotal < 0) {
      level = 'FAIL'; allowBuy = false; allowSell = false;
      reasons.push('市场总评分缺失（scTotal<0）');
    }
    const dataComplete = finite(num(snapshot.dataComplete)) ? num(snapshot.dataComplete) : 0;
    const dataMissing = String(snapshot.dataMissing || '');
    if (dataComplete <= 2) {
      level = 'FAIL'; allowBuy = false; allowSell = false;
      reasons.push('核心数据完整度仅 ' + dataComplete + '/5');
    } else if (dataMissing) {
      if (/趋势|量能|赚钱|情绪|评分|四线/.test(dataMissing)) {
        level = 'FAIL'; allowBuy = false; allowSell = false;
        reasons.push('核心数据缺失：' + dataMissing);
      } else if (level === 'PASS') {
        level = 'WARN'; allowBuy = false;
        reasons.push('非核心数据缺失：' + dataMissing + '（仅允许卖出/风控单）');
      }
    }
    if (dataComplete < 5 && level === 'PASS') {
      level = 'WARN'; allowBuy = false;
      reasons.push('数据完整度 ' + dataComplete + '/5，买入仅可预演');
    }
    if (snapshot.warnings && /失败|降级|限流/.test(snapshot.warnings)) {
      if (level === 'PASS' || level === 'WARN') {
        level = 'WARN'; allowBuy = false;
        reasons.push('数据源降级/告警：' + snapshot.warnings);
      }
    }
    const klines = snapshot.klines || {};
    const activeHoldings = holdings.filter(function (h) { return (num(h.amount) || 0) > 0.005; });
    let covered = 0;
    activeHoldings.forEach(function (h) { const kk = klines[h.code]; if (kk && kk.ok && (num(kk.bars) || 0) >= 60) covered++; });
    res.klineCoverage = { covered: covered, total: activeHoldings.length };
    if (activeHoldings.length > 0 && covered === 0 && level === 'PASS') {
      level = 'WARN'; allowBuy = false;
      reasons.push('持仓代理K线历史不足60根或不完整，买入仅可预演');
    }
    if (level === 'FAIL') { allowBuy = false; allowSell = false; }
    if (level === 'WARN') { allowBuy = false; }
    if (!reasons.length) reasons.push('数据审计通过');
    res.dataStatus = level; res.dataReasons = reasons.slice(); res.auditReasons = reasons.slice(); res.stale = stale;
    const coverage = (finite(num(snapshot.scoreCoverage)) && num(snapshot.scoreCoverage) > 0.01)
      ? Math.max(0, Math.min(100, num(snapshot.scoreCoverage)))
      : Math.max(0, Math.min(100, dataComplete * 20.0));
    res.scoreCoverage = coverage;

    // ---- 档位：覆盖度硬闸门 + 两日确认（桌面 v4 ResolveConfirmedBand 同口径）----
    let rawBand = '中性';
    if (String(snapshot.band || '').indexOf('进攻') >= 0) rawBand = '进攻';
    else if (String(snapshot.band || '').indexOf('防守') >= 0) rawBand = '防守';
    let band = rawBand;
    let confirmNote = '';
    if (level === 'FAIL') {
      band = '防守'; confirmNote = '数据审计 FAIL：强制防守';
    } else {
      const coverCtx = { hasSnapshot: true, scTotal: scTotal, dataComplete: dataComplete, scoreCoverage: coverage };
      const bandBefore = [pcfg.stableBand || '', pcfg.pendingBand || '', num(pcfg.pendingBandDays) || 0, pcfg.pendingBandDate || ''].join('|');
      const br = resolveConfirmedBand(pcfg, rawBand, coverCtx, now);
      band = br.band; confirmNote = br.note;
      const bandAfter = [pcfg.stableBand || '', pcfg.pendingBand || '', num(pcfg.pendingBandDays) || 0, pcfg.pendingBandDate || ''].join('|');
      if (bandBefore !== bandAfter) planDirty = true;
    }
    res.band = band;
    res.confirmNote = confirmNote;

    const totalAssets = fundsTotal + ledgerCash;
    res.totalAssets = totalAssets;
    if (totalAssets <= 0.01) { res.ok = false; res.error = '总资产为0，无法计算目标金额'; return res; }
    const reserve = Math.max(0, num(pcfg.minCashReserve) || 0);
    res.minCashReserve = reserve;
    const cashRatio = band === '进攻' ? clamp01(pcfg.cashRatioAttack) : (band === '防守' ? clamp01(pcfg.cashRatioDefense) : clamp01(pcfg.cashRatioNeutral));
    let targetCash = Math.max(totalAssets * cashRatio, reserve);
    if (targetCash > totalAssets) targetCash = totalAssets;
    if (targetCash < 0) targetCash = 0;
    targetCash = round2(targetCash);
    const targetEquity = round2(Math.max(0, totalAssets - targetCash));
    res.targetCash = targetCash; res.targetEquity = targetEquity; res.targetRatio = totalAssets > 0 ? targetEquity / totalAssets : 0;
    res.cashRatio = cashRatio; res.currentEquity = fundsTotal;
    if (reserve > totalAssets + 0.01) res.notices.push('最低保留现金 ¥' + reserve.toFixed(2) + ' 高于总资产 ¥' + totalAssets.toFixed(2) + '：目标权益按 0 处理');

    // ---- 回撤 / 日周月亏损限额（桌面 ComputeRiskMetrics：只读今天之前的 assetHistory；周/月按第5/20个历史点）----
    const histByDate = {};
    const histRaw = Array.isArray(pcfg.assetHistory) ? pcfg.assetHistory : [];
    histRaw.forEach(function (pt) {
      if (!pt) return;
      const d = String(pt.date || '');
      const v = num(pt.totalAssets);
      if (/^\d{4}-\d{2}-\d{2}$/.test(d) && d < today && finite(v) && v > 0) histByDate[d] = v;
    });
    const histDates = Object.keys(histByDate).sort();
    let highWater = totalAssets;
    if (histDates.length) {
      let peak = 0;
      histDates.forEach(function (d) { if (histByDate[d] > peak) peak = histByDate[d]; });
      highWater = Math.max(peak, totalAssets);
    } else {
      res.notices.push('风控历史为空：回撤/日周月亏损从本次起按每日总资产（持仓+当时现金）记录');
    }
    const drawdownPct = highWater > 0 ? Math.max(0, (highWater - totalAssets) / highWater * 100) : 0;
    const histVals = histDates.map(function (d) { return histByDate[d]; });
    const prevDaily = histVals.length ? histVals[histVals.length - 1] : NaN;
    const prevWeek = histVals.length >= 5 ? histVals[histVals.length - 5] : NaN;
    const prevMonth = histVals.length >= 20 ? histVals[histVals.length - 20] : NaN;
    const dailyPnlPct = finite(prevDaily) && prevDaily > 0 ? (totalAssets / prevDaily - 1.0) * 100.0 : NaN;
    const weeklyPnlPct = finite(prevWeek) && prevWeek > 0 ? (totalAssets / prevWeek - 1.0) * 100.0 : NaN;
    const monthlyPnlPct = finite(prevMonth) && prevMonth > 0 ? (totalAssets / prevMonth - 1.0) * 100.0 : NaN;
    if (histDates.length) {
      const lastHistDate = parseDateOnly(histDates[histDates.length - 1]);
      if (lastHistDate) {
        const gapDays = Math.round((baseDate.getTime() - lastHistDate.getTime()) / 86400000);
        if (gapDays > 10) res.notices.push('风控历史最后记录日 ' + histDates[histDates.length - 1] + ' 距今超过 10 天：回撤/周月亏损按旧基数计算，请核对持仓与现金');
      }
    }
    res.highWater = highWater; res.drawdownPct = drawdownPct;
    res.dailyPnlPct = dailyPnlPct; res.weeklyPnlPct = weeklyPnlPct; res.monthlyPnlPct = monthlyPnlPct;
    // 现金/持仓基准日陈旧校验（与桌面 BuildNow 同口径）
    let cashBase = String(pcfg.cashUpdatedAt || '').slice(0, 10);
    if (!cashBase && data && data.openingDate) cashBase = String(data.openingDate).slice(0, 10);
    const cbDate = parseDateOnly(cashBase);
    if (cbDate) {
      const cbDays = Math.round((baseDate.getTime() - cbDate.getTime()) / 86400000);
      if (cbDays > (num(pcfg.cashStaleDays) || 15)) res.notices.push('现金/持仓基准日 ' + cashBase + ' 已 ' + cbDays + ' 天未更新（阈值 ' + (num(pcfg.cashStaleDays) || 15) + ' 天），请核对可用现金与持仓金额');
    }

    // 记录今日总资产点（供下一交易日计算回撤/亏损限额）
    if (data.plan && typeof data.plan === 'object') {
      const arr = [];
      const seenDates = {};
      histRaw.forEach(function (pt) {
        if (!pt) return;
        const d = String(pt.date || ''); const v = num(pt.totalAssets);
        if (!/^\d{4}-\d{2}-\d{2}$/.test(d) || !finite(v) || v <= 0 || seenDates[d]) return;
        seenDates[d] = true; arr.push({ date: d, totalAssets: round2(v) });
      });
      const curIdx = arr.findIndex(function (pt) { return pt.date === today; });
      if (curIdx >= 0) {
        if (Math.abs(arr[curIdx].totalAssets - totalAssets) > 0.005) { arr[curIdx] = { date: today, totalAssets: round2(totalAssets) }; planDirty = true; }
      } else { arr.push({ date: today, totalAssets: round2(totalAssets) }); planDirty = true; }
      arr.sort(function (a, b) { return a.date < b.date ? -1 : (a.date > b.date ? 1 : 0); });
      pcfg.assetHistory = arr.slice(-500);
      res.assetPointCount = pcfg.assetHistory.length;
    }

    // 回撤 15% 熔断：当日禁止买入并进入 5 个交易日冷静期
    let circuitUntil = String(pcfg.circuitBreakerUntil || '');
    if (drawdownPct >= 15) {
      if (!circuitUntil || circuitUntil < today) {
        circuitUntil = dateStr(addTradingDays(baseDate, 5));
        pcfg.circuitBreakerUntil = circuitUntil; planDirty = true;
      }
    } else if (circuitUntil && circuitUntil < today) {
      if (pcfg.circuitBreakerUntil) { delete pcfg.circuitBreakerUntil; planDirty = true; }
      circuitUntil = '';
    }
    const circuitActive = !!circuitUntil && circuitUntil >= today;
    res.circuitBreakerUntil = circuitActive ? circuitUntil : '';
    const circuitText = circuitActive ? ('组合回撤 ≥15% 熔断冷静期中：禁止新增买入，冷静至 ' + circuitUntil + '（触发后 5 个交易日）') : '';

    // ---- 现金独立仓位 + 跨日分批建仓（桌面 v4 BuildBuyBudget / QpBatchPlan 同口径）----
    const spendable = Math.max(0, cashAvailable - targetCash);
    const rawBuyGap = Math.max(0, Math.min(spendable, Math.max(0, targetEquity - fundsTotal)));
    const batchBeforeStart = pcfg.batchStartDate || '';
    const batchBeforePlanned = Math.round(num(pcfg.batchPlannedDays) || 0);
    const batch = resolveBatch(pcfg, now, totalAssets, rawBuyGap);
    if (batch.changed || batchBeforeStart !== (pcfg.batchStartDate || '') || batchBeforePlanned !== (Math.round(num(pcfg.batchPlannedDays) || 0))) planDirty = true;
    let buyBudget = buildBuyBudgetV4(cashAvailable, fundsTotal, targetEquity, targetCash, pcfg, drawdownPct, dailyPnlPct, weeklyPnlPct, monthlyPnlPct, circuitActive, batch.remainDays);
    res.rawBuyBudget = round2(rawBuyGap); res.batchRemainingGap = round2(rawBuyGap);
    res.dailyBudgetBase = round2(rawBuyGap / Math.max(1, batch.remainDays));
    res.batchDays = batch.days; res.batchDay = batch.day; res.batchRemainDays = batch.remainDays; res.batchStartDate = batch.startDate;
    let budgetBlockReason = '', budgetReduced = false, budgetReduceReason = '';
    if (circuitText) budgetBlockReason = circuitText;
    if (finite(drawdownPct)) {
      if (drawdownPct >= 15) budgetBlockReason = '组合自高点回撤 ' + drawdownPct.toFixed(1) + '% ≥15%，熔断冷静期禁止新增买入';
      else if (drawdownPct >= 10.0 && !budgetBlockReason) budgetBlockReason = '组合自高点回撤 ' + drawdownPct.toFixed(1) + '% ≥10%，暂停新增买入';
      else if (drawdownPct >= 5.0) { budgetReduced = true; budgetReduceReason = '回撤 ' + drawdownPct.toFixed(1) + '% ≥ 5%，当日买入预算减半'; }
    }
    if (finite(dailyPnlPct) && dailyPnlPct <= -(num(pcfg.dailyLossLimitPct) || 0.02) * 100 && !budgetBlockReason)
      budgetBlockReason = '单日亏损 ' + dailyPnlPct.toFixed(2) + '% 触及 -' + ((num(pcfg.dailyLossLimitPct) || 0.02) * 100).toFixed(0) + '% 限额，今日暂停新增买入';
    if (finite(monthlyPnlPct) && monthlyPnlPct <= -(num(pcfg.monthlyLossLimitPct) || 0.10) * 100 && !budgetBlockReason)
      budgetBlockReason = '本月亏损 ' + monthlyPnlPct.toFixed(2) + '% 触及 -' + ((num(pcfg.monthlyLossLimitPct) || 0.10) * 100).toFixed(0) + '% 限额，暂停新增买入';
    if (finite(weeklyPnlPct) && weeklyPnlPct <= -(num(pcfg.weeklyLossLimitPct) || 0.05) * 100 && !budgetReduced) {
      budgetReduced = true; budgetReduceReason = '周亏损 ' + weeklyPnlPct.toFixed(2) + '% 触及 -' + ((num(pcfg.weeklyLossLimitPct) || 0.05) * 100).toFixed(0) + '% 限额，当日买入预算减半';
    }
    if (budgetBlockReason) buyBudget = 0;
    res.buyBudget = buyBudget; res.budgetBlockReason = budgetBlockReason;
    res.budgetReduced = budgetReduced; res.budgetReduceReason = budgetReduceReason;
    const batchLabel = batchModeLabel(pcfg);
    res.bandReason = '档位=' + band + (confirmNote ? '（' + confirmNote + '）' : '') +
      ' · 目标现金比例 ' + (cashRatio * 100).toFixed(0) + '%（档位目标现金=max(总资产×比例, 最低保留)）→ 目标现金 ¥' + targetCash.toFixed(2) +
      ' · 目标权益 ¥' + targetEquity.toFixed(2) + '（' + (res.targetRatio * 100).toFixed(1) + '%）' +
      (reserve > 0.005 ? ' · 最低保留现金 ¥' + reserve.toFixed(2) : '') +
      ' · 分批 ' + batchLabel + ' 第' + batch.day + '/' + batch.days + '日' +
      ' · 数据审计 ' + level + '（' + reasons[0] + '） · 总览评分 ' + (finite(scTotal) ? Math.round(scTotal) : '—') + ' 分';
    if (pcfg.cashMode === 'auto') res.notices.push('自动配置模式：目标权重按当前持仓金额占比自动计算（只读预览，不覆盖手工目标权重）；暂停/限购/数据未通过对应的金额留在现金，不重分配给其他基金');
    if (rawBuyGap > 0.01 && batch.days > 1) {
      res.notices.push('跨日分批建仓（' + batchLabel + '）：第 ' + batch.day + '/' + batch.days + ' 个交易日（起始 ' + batch.startDate + '），剩余缺口 ¥' + round2(rawBuyGap).toFixed(2) + ' ÷ 剩余 ' + batch.remainDays + ' 天 = 今日基准上限 ¥' + res.dailyBudgetBase.toFixed(2) + '，当日生效预算 ¥' + res.buyBudget.toFixed(2) + '；同基金同日最多 1 笔合并提交');
    } else if (rawBuyGap > 0.01 && batch.days === 1) {
      res.notices.push('一次性买入（' + batchLabel + '）：组合缺口占 ' + (totalAssets > 0 ? (rawBuyGap / totalAssets * 100).toFixed(1) : '0') + '% 总资产；同基金同日最多 1 笔合并提交（15:00 前按同一净值）');
    }

    const tradingDay = snapshot.tradingDay !== false && isTradingDay(now);
    res.actionable = isActionableWindow(now, tradingDay);
    res.windowStatus = windowStatus(now, tradingDay);

    const sells = {}; const blocked = []; const buyWants = [];
    const pendingOutByCode = {};
    if (data.portfolio && Array.isArray(data.portfolio.trades)) {
      data.portfolio.trades.forEach(function (t) {
        if (!t || String(t.status || 'confirmed').trim().toLowerCase() !== 'pending') return;
        const ty = String(t.type || '').toLowerCase();
        if ((ty === 'sell' || ty === 'cashdividend') && num(t.amount) > 0)
          pendingOutByCode[t.code] = (pendingOutByCode[t.code] || 0) + num(t.amount);
      });
    }
    const groupExposure = {};
    holdings.forEach(function (h) {
      const g = h.group || '其他';
      if (!groupExposure[g]) groupExposure[g] = 0;
      groupExposure[g] += num(h.amount) || 0;
    });
    const holdingsTotal = fundsTotal;
    const existingRiskTotal = holdingsTotal * 0.10;
    const posAmounts = holdings.map(function (h) { return Math.max(0, num(h.amount) || 0); }).filter(function (v) { return v > 0; }).sort(function (a, b) { return b - a; });
    const top2NowInit = posAmounts.slice(0, 2).reduce(function (a, v) { return a + v; }, 0);
    const notices = res.notices;
    holdings.forEach(function (f) {
      const cur = num(f.amount) || 0;
      const availableCur = Math.max(0, cur - (pendingOutByCode[f.code] || 0));
      const profit = num(f.holdingProfit) || 0;
      const w = effectiveWeights[f.code] || 0;
      const targetAmt = round2(targetEquity * w / 100);
      const diff = targetAmt - cur;
      const curW = totalAssets > 0 ? cur / totalAssets * 100 : 0;
      const targetW = totalAssets > 0 ? targetAmt / totalAssets * 100 : 0;
      const wDiff = totalAssets > 0 ? diff / totalAssets * 100 : 0;
      const tr = targetOf(f.code);
      const role = roleOf(f, tr && tr.strategyType);
      const bandUsed = (role === 'core' || role === 'value') ? pcfg.coreBand : pcfg.band;
      const qdii = isQdii(f);
      if (f.exchangeTraded) {
        res.targetRows.push({ code: f.code, name: f.name, amount: cur, targetAmount: targetAmt, targetWeight: targetW, currentWeight: curW, diff: diff, configWeight: w, manualWeight: weightOf(f.code), group: f.group || '', qdii: qdii, strategyType: role, strategyRaw: (tr && tr.strategyType) || '' });
        return;
      }
      // 2.1 类型化止损/止盈矩阵
      const kn = klines[f.code];
      const gain = gainPctOf(cur, profit);
      const hDays = holdingTradingDays(data, f.code, now);
      const tpDoneMap = (pcfg.takeProfitDone && typeof pcfg.takeProfitDone === 'object' && !Array.isArray(pcfg.takeProfitDone)) ? pcfg.takeProfitDone : {};
      const tpMask = (num(tpDoneMap[f.code]) | 0);
      if (pcfg.enableShortTerm && cur > 0.005) {
        const sd = stopDecision(role, kn && kn.tech, kn ? (num(kn.bars) || 0) : 0, gain, hDays, pcfg, tpMask);
        if (sd.action === 'review') {
          notices.push(f.code + ' ' + f.name + '：人工复核——' + sd.reason);
        } else if (sd.action === 'sell' && sd.sellRatio > 0) {
          const stAmt = round2(Math.min(cur * sd.sellRatio, availableCur));
          if (stAmt > 0.005) {
            const kindLabel = sd.kind === 'takeProfit' ? '止盈' : (sd.kind === 'timeStop' ? '时间止损' : (sd.kind === 'trailing' ? '移动止盈' : (sd.kind === 'atrStop' ? 'ATR止损' : '止损')));
            const ratioLabel = sd.sellRatio >= 0.999 ? '100%' : (sd.sellRatio >= 0.66 ? '2/3' : (sd.sellRatio >= 0.49 ? '1/2' : '1/3'));
            sells[f.code] = {
              id: today + '|sell|' + f.code + '|short', code: f.code, name: f.name, side: 'sell', type: 'short',
              amount: stAmt, currentAmount: cur, targetAmount: targetAmt, currentWeight: curW, targetWeight: targetW,
              configuredWeight: w, strategyType: role, status: 'ok', lockReason: '', feeRate: NaN, feeAmount: 0, holdingDays: NaN,
              confidence: sd.confidence, invalidationRule: sd.invalidationRule, profitTargetRule: sd.profitTargetRule,
              stopKind: sd.kind || '', takeProfitTier: sd.tier || 0,
              reason: sd.reason + '（' + kindLabel + '，卖' + ratioLabel + '）',
              detail: '触发规则：' + sd.reason + '；类型化止损矩阵（' + roleLabel(role) + '）；当前 ¥' + cur.toFixed(2) + '，本次卖出 ¥' + stAmt.toFixed(2),
              feeNote: '', gate: '', blockReason: '', executable: false, diff: diff, klineProxy: kn && kn.proxyLabel ? kn.proxyLabel : ''
            };
          }
        }
      }
      // 2.2 再平衡卖出（与止损信号合并：取较大金额，保留止损优先级；大额目标再平衡卖出分 2 个交易日）
      if (diff < 0 && Math.abs(diff) >= pcfg.minDiff && Math.abs(wDiff) >= bandUsed) {
        const excessAmt = round2(Math.min(Math.min(-diff, cur), availableCur));
        let amt = excessAmt;
        let splitNote = '';
        if (excessAmt > 0.005) {
          const hasStop = !!sells[f.code];
          if (hasStop) {
            if (pcfg.rebalanceSellStart && pcfg.rebalanceSellStart[f.code]) { delete pcfg.rebalanceSellStart[f.code]; planDirty = true; }
          } else {
            const largeSell = excessAmt > totalAssets * 0.05 || excessAmt > cur * 0.10;
            if (largeSell) {
              const startStr = pcfg.rebalanceSellStart ? pcfg.rebalanceSellStart[f.code] : '';
              const splitStart = startStr ? parseDateOnly(startStr) : null;
              if (!splitStart || splitStart > baseDate) {
                if (!pcfg.rebalanceSellStart) pcfg.rebalanceSellStart = {};
                pcfg.rebalanceSellStart[f.code] = today; planDirty = true;
                amt = round2(excessAmt * 0.5);
                splitNote = '目标再平衡大额卖出分批：第 1/2 个交易日先卖 50%（>总资产5% 或 >持仓10%），余款下一交易日卖出';
              } else {
                const splitElapsed = countTradingDays(splitStart, baseDate);
                if (splitElapsed <= 0) {
                  amt = round2(excessAmt * 0.5);
                  splitNote = '目标再平衡大额卖出分批：第 1/2 个交易日先卖 50%';
                } else {
                  amt = excessAmt;
                  delete pcfg.rebalanceSellStart[f.code]; planDirty = true;
                  splitNote = '目标再平衡大额卖出分批：第 2/2 个交易日卖出剩余目标差额';
                }
              }
            } else if (pcfg.rebalanceSellStart && pcfg.rebalanceSellStart[f.code]) { delete pcfg.rebalanceSellStart[f.code]; planDirty = true; }
          }
        }
        if (amt > 0.005) {
          if (sells[f.code]) {
            sells[f.code].reason += '；并触发再平衡减仓：当前 ' + curW.toFixed(1) + '% → 实际目标 ' + targetW.toFixed(1) + '%（配置 ' + w.toFixed(1) + '% × 档位 ' + res.targetRatio.toFixed(2) + '）' + (splitNote ? '；' + splitNote : '');
            if (amt > sells[f.code].amount) {
              sells[f.code].amount = amt;
              sells[f.code].detail += '；再平衡差额 ¥' + diff.toFixed(2) + '，按最大卖出金额合并为 ¥' + amt.toFixed(2) + (splitNote ? '；' + splitNote : '');
            }
          } else {
            sells[f.code] = {
              id: today + '|sell|' + f.code + '|rebalance', code: f.code, name: f.name, side: 'sell', type: 'rebalance',
              amount: amt, currentAmount: cur, targetAmount: targetAmt, currentWeight: curW, targetWeight: targetW,
              configuredWeight: w, strategyType: role, status: 'ok', lockReason: '', feeRate: NaN, feeAmount: 0, holdingDays: NaN,
              invalidationRule: invalidationRule(role), profitTargetRule: profitRule(role),
              reason: '再平衡：当前 ' + curW.toFixed(1) + '% → 实际目标 ' + targetW.toFixed(1) + '%（配置 ' + w.toFixed(1) + '% × 档位 ' + res.targetRatio.toFixed(2) + '），超配 ' + Math.abs(wDiff).toFixed(1) + ' 个百分点（≥' + roleLabel(role) + '带宽 ' + bandUsed.toFixed(1) + '%）' + (splitNote ? '；' + splitNote : ''),
              detail: '目标金额 ¥' + targetAmt.toFixed(2) + ' · 当前 ¥' + cur.toFixed(2) + ' · 差额 ¥' + (diff < 0 ? '-' : '') + Math.abs(diff).toFixed(2) + (splitNote ? '；' + splitNote : ''),
              feeNote: '', gate: '', blockReason: '', executable: false, diff: diff
            };
          }
        }
      }
      if (diff > 0 && diff >= pcfg.minDiff && Math.abs(wDiff) >= bandUsed) {
        buyWants.push({ fund: f, diff: diff, cur: cur, targetAmt: targetAmt, curW: curW, targetW: targetW, w: w, role: role });
      }
      res.targetRows.push({ code: f.code, name: f.name, amount: cur, targetAmount: targetAmt, targetWeight: targetW, currentWeight: curW, diff: diff, configWeight: w, manualWeight: weightOf(f.code), group: f.group || '', qdii: qdii, strategyType: role, strategyRaw: (tr && tr.strategyType) || '' });
    });

    // 3) 卖出校验（费用/持有期/数据审计）
    const allSells = [];
    Object.keys(sells).forEach(function (code) {
      const o = sells[code];
      const f = holdings.filter(function (h) { return h.code === code; })[0] || { code: code, name: o.name };
      const qdii = isQdii(f);
      const curAmt = num(f.amount) || 0;
      if (f.exchangeTraded) { notices.push(code + ' ' + o.name + '：场内 ETF/股票不适用场外申赎规则，已跳过卖单（请在券商端交易）'); return; }
      const pendingOut = pendingOutByCode[code] || 0;
      const availableAmt = Math.max(0, curAmt - pendingOut);
      if (availableAmt <= 0.005) { notices.push(code + ' ' + o.name + '：当前持仓均已有待确认卖出/现金分红占用，不重复生成卖单'); return; }
      if (o.amount > availableAmt) {
        o.amount = round2(availableAmt);
        o.detail += '；待确认卖出/现金分红占用 ¥' + pendingOut.toFixed(2) + '，本次最多可卖 ¥' + availableAmt.toFixed(2);
      }
      const minSell = Math.max(0, num(f.minRedeemAmount) > 0 ? num(f.minRedeemAmount) : pcfg.minRedeemAmount);
      const fullRedeem = o.amount >= availableAmt - 0.005;
      if (!fullRedeem && o.amount < minSell) return;
      const hardGuard = Math.max(pcfg.feeGuardDays, Math.max(0, Math.round(num(f.lockDays) || 0)));
      const fc = holdingFeeInfo(data, code, curAmt, now, hardGuard, qdii);
      const eligibleAvail = Math.min(fc.eligible, availableAmt);
      o.holdingDays = fc.heldDays;
      if (f.redeemPaused) {
        o.status = 'locked';
        o.lockReason = '基金已设置暂停赎回（以基金公告为准），不列入可执行卖单';
        o.feeNote = o.lockReason;
        allSells.push(o);
        return;
      }
      const lock = hardGuard > 0 && eligibleAvail < Math.min(o.amount, availableAmt) - 0.005;
      if (lock) {
        if (eligibleAvail >= minSell || (eligibleAvail >= availableAmt - 0.005 && eligibleAvail > 0)) {
          notices.push(code + ' ' + o.name + '：仅 ¥' + eligibleAvail.toFixed(2) + ' 持有满 ' + hardGuard + ' 天且未被待确认流水占用，卖出金额已按可卖份额下调');
          o.amount = round2(eligibleAvail);
          o.status = 'ok';
          o.feeRate = fc.feeRate;
          o.feeAmount = round2(o.amount * fc.feeRate);
          o.feeNote = feeNoteFor(fc, hardGuard, o.amount, f, qdii);
        } else {
          o.status = 'locked';
          o.feeRate = fc.feeRate;
          o.feeAmount = round2(o.amount * fc.feeRate);
          o.lockReason = fc.snapshotHeld ? '期初快照按已满 ' + Math.max(7, hardGuard) + ' 天处理，不应冻结' :
            ('持有约 ' + Math.round(finite(fc.heldDays) ? fc.heldDays : 0) + ' 天 < ' + hardGuard + ' 天（' + (shareClass(f) === 'A' ? 'A类' : (shareClass(f) === 'C' ? 'C类' : (shareClass(f) === 'E' ? 'E类' : (shareClass(f) === 'I' ? 'I类' : '未识别份额')))) + '；持有期按申赎确认日计算），预计赎回费 ' + (fc.feeRate * 100).toFixed(2) + '%（约 ¥' + o.feeAmount.toFixed(2) + '）');
          o.feeNote = fc.snapshotHeld ? feeNoteFor(fc, hardGuard, o.amount, f, qdii) : ('未满 ' + hardGuard + ' 天：预计赎回费约 ¥' + o.feeAmount.toFixed(2) + '（' + (fc.feeRate * 100).toFixed(2) + '%）；已冻结，不自动列入执行');
        }
      } else {
        o.status = 'ok';
        o.feeRate = fc.feeRate;
        o.feeAmount = round2(o.amount * fc.feeRate);
        o.feeNote = feeNoteFor(fc, hardGuard, o.amount, f, qdii);
      }
      if (!allowSell && o.status !== 'locked') {
        o.status = 'review';
        o.lockReason = '数据审计 ' + level + '：' + reasons[0] + '；卖单转人工复核';
      }
      allSells.push(o);
    });

    // 4) 买入候选：统一 Risk Gate（数据/防守/冲突/费用/冷静期/预算/亏损仓/入场/RR/风险预算/核心卫星/前二/风险贡献上限）
    const buys = [];
    buyWants.sort(function (a, b) { return b.diff - a.diff; });
    let cashLeft = Math.min(cashAvailable, res.buyBudget);
    let buyBudgetLeft = cashLeft;
    let blockedShowLeft = buyBudgetLeft;
    let equityGapLeft = Math.max(0, targetEquity - fundsTotal);
    let riskUsed = 0;
    let existingRiskNow = existingRiskTotal;
    let top2Now = top2NowInit;
    const auditReason = '数据审计 ' + level + '：' + reasons[0];
    const pfTrades = (data.portfolio && Array.isArray(data.portfolio.trades)) ? data.portfolio.trades : [];
    const sellConflict = {};
    allSells.forEach(function (o) { sellConflict[o.code] = true; });
    pfTrades.forEach(function (t) {
      if (!t || !t.code) return;
      const ty = String(t.type || '').toLowerCase();
      const st = String(t.status || 'confirmed').trim().toLowerCase();
      if (ty === 'sell' && st === 'pending') sellConflict[t.code] = true;
    });
    function lastSellInfo(code) {
      let lastDate = null, lastNote = '';
      pfTrades.forEach(function (t) {
        if (!t || t.code !== code) return;
        const ty = String(t.type || '').toLowerCase();
        if (ty !== 'sell') return;
        const st = String(t.status || 'confirmed').trim().toLowerCase();
        if (st !== 'confirmed') return;
        const d = parseDateOnly(t.date);
        if (!d || d.getTime() > baseDate.getTime()) return;
        if (!lastDate || d.getTime() >= lastDate.getTime()) { lastDate = d; lastNote = String(t.note || ''); }
      });
      if (!lastDate) return { daysAgo: -1, tradingDaysAgo: -1, wasStop: false };
      const daysAgo = Math.max(0, Math.round((baseDate.getTime() - lastDate.getTime()) / 86400000));
      const tradingDaysAgo = Math.max(0, countTradingDays(lastDate, baseDate));
      const wasStop = ['止损', '止盈', '移动止盈', 'ATR', '时间止损'].some(function (s) { return lastNote.indexOf(s) >= 0; });
      return { daysAgo: daysAgo, tradingDaysAgo: tradingDaysAgo, wasStop: wasStop };
    }
    const benchK = klines['__bench_hs300'];
    const batchNote = '第' + batch.day + '/' + batch.days + '批（' + batchLabel + (batch.days > 1 ? '，剩余缺口÷剩余' + batch.remainDays + '日' : '') + '）';
    buyWants.forEach(function (bw) {
      const f = bw.fund; const role = bw.role;
      const group = f.group || '其他';
      const buyFee = buyFeeRate(f);
      const redeemFee = 0.015;
      const gapBuffer = 0.015;
      const minBuy = num(f.minBuyAmount) > 0 ? num(f.minBuyAmount) : pcfg.minTrade;
      const entry = evaluateEntry(role, klines[f.code], buyFee, redeemFee, benchK);
      const sellInfo = lastSellInfo(f.code);
      const cooldown = sellInfo.wasStop ? pcfg.stopCooldownDays : pcfg.rebalanceCooldownDays;
      let gate = '', message = '', pass = false, amt = 0, riskAmt = 0, riskPct = 0;
      if (f.purchasePaused) { gate = 'PAUSED'; message = '基金已设置暂停申购/限大额（以基金公告为准），不生成买单'; }
      else if (f.exchangeTraded) { gate = 'PAUSED'; message = '场内 ETF/股票不适用场外申赎规则，不生成买单（请在券商端交易）'; }
      else if (!allowBuy) { gate = 'DATA'; message = auditReason; }
      else if (band === '防守' && pcfg.defenseNoBuy) { gate = 'DEFENSE'; message = '防守档禁止主动买入（含低配补齐）'; }
      else if (sellConflict[f.code]) { gate = 'CONFLICT'; message = '同基金存在卖出/待确认卖单/冻结卖单，禁止反向买入'; }
      else if (sellInfo.daysAgo >= 0 && sellInfo.daysAgo < Math.max(1, pcfg.feeGuardDays)) {
        gate = 'FEE'; message = '该基金 ' + Math.max(1, pcfg.feeGuardDays) + ' 个自然日内有卖出记录（距今 ' + sellInfo.daysAgo + ' 天），防来回申赎费禁止再买';
      } else if (cooldown > 0 && sellInfo.tradingDaysAgo >= 0 && sellInfo.tradingDaysAgo < cooldown) {
        gate = 'COOLDOWN';
        message = (sellInfo.wasStop ? '止损/止盈后冷静期 ' : '再平衡卖出后冷静期 ') + cooldown + ' 个交易日（已过 ' + sellInfo.tradingDaysAgo + ' 日），暂不买回';
      } else if (budgetBlockReason) {
        gate = 'RISK'; message = budgetBlockReason + '；当日买入预算 ¥' + Math.max(0, res.buyBudget).toFixed(2) + '，未生成可执行买单';
      } else if (bw.cur > 0.005 && (num(f.holdingProfit) || 0) < -0.01) {
        gate = 'ENTRY'; message = '亏损仓禁止补仓摊低成本（持仓收益 -¥' + Math.abs(num(f.holdingProfit) || 0).toFixed(2) + '）';
      } else if (!entry.ok) { gate = 'ENTRY'; message = entry.reason || '买入逻辑未通过'; }
      else if ((role === 'trend' || role === 'reversal') && (!finite(entry.rr) || entry.rr < 2.0)) {
        gate = 'RR'; message = '含费盈亏比 R:R ' + (finite(entry.rr) ? entry.rr.toFixed(2) : '—') + ' < 2.0（止损 ' + entry.stopDist.toFixed(1) + '% + 费用/跳空缓冲）';
      } else {
        const stopFrac = Math.max(0.01, entry.stopDist / 100);
        const perDollarRisk = stopFrac + buyFee + redeemFee + gapBuffer;
        const coreRole = role === 'core' || role === 'value';
        let fundCapPct = coreRole ? pcfg.coreMaxFundPct : pcfg.satMaxFundPct;
        if (!(fundCapPct > 0)) fundCapPct = pcfg.maxFundPct > 0 ? pcfg.maxFundPct : (coreRole ? 40 : 20);
        const maxFundAdd = totalAssets * fundCapPct / 100.0 - bw.cur;
        const maxClusterAdd = totalAssets * pcfg.maxClusterPct / 100.0 - (groupExposure[group] || 0);
        let maxTop2Add = Infinity;
        if (pcfg.top2MaxPct > 0 && top2Now >= 0) maxTop2Add = totalAssets * pcfg.top2MaxPct / 100.0 - top2Now;
        let maxRiskContribAdd = Infinity;
        if (pcfg.riskContribMaxPct > 0 && pcfg.riskContribMaxPct < 99.9 && existingRiskNow > 0.01 && perDollarRisk > 0) {
          const rrShare = pcfg.riskContribMaxPct / 100.0;
          maxRiskContribAdd = rrShare / Math.max(0.01, 1.0 - rrShare) * existingRiskNow / perDollarRisk;
        }
        const maxRiskAmt = Math.min(totalAssets * riskPerTradePct, Math.max(0, totalAssets * maxDailyRiskPct - riskUsed));
        const riskCapAmount = perDollarRisk > 0 ? maxRiskAmt / perDollarRisk : 0;
        const caps = [bw.diff, cashLeft, equityGapLeft, maxFundAdd, maxClusterAdd, maxTop2Add, maxRiskContribAdd, riskCapAmount];
        const gates = ['ENTRY', 'BUDGET', 'BUDGET', 'CAP', 'CAP', 'CAP', 'CAP', 'RISK'];
        let lim = 0;
        for (let i = 1; i < caps.length; i++) if (caps[i] < caps[lim]) lim = i;
        amt = Math.max(0, caps[lim]);
        if (amt < minBuy) {
          gate = gates[lim];
          if (gate === 'CAP') {
            if (lim === 3) message = (coreRole ? '核心' : '卫星') + '单只上限 ' + fundCapPct.toFixed(2) + '%（占总资产）已满，只减不增';
            else if (lim === 4) message = '同主题/高相关簇 ' + pcfg.maxClusterPct.toFixed(2) + '% 上限已满，禁止加仓';
            else if (lim === 5) message = '前两大持仓合计 ' + pcfg.top2MaxPct.toFixed(2) + '% 上限已满，禁止加仓';
            else message = '单只风险贡献 ' + pcfg.riskContribMaxPct.toFixed(2) + '% 上限已满，禁止加仓';
          } else if (gate === 'RISK') message = '单笔风险≤' + (riskPerTradePct * 100).toFixed(2) + '% / 日风险≤' + (maxDailyRiskPct * 100).toFixed(2) + '% 预算不足，按风险倒推可买金额低于最低 ¥' + minBuy.toFixed(0);
          else if (gate === 'BUDGET') message = '当日买入预算' + (budgetReduced ? '（已按回撤/周亏损限额折半）' : '') + '不足：可用预算 ¥' + cashLeft.toFixed(2) + ' / 目标权益余量 ¥' + equityGapLeft.toFixed(2) + '，低于单笔最低 ¥' + minBuy.toFixed(0);
          else message = '低配差额不足最低交易金额 ¥' + minBuy.toFixed(0);
        } else {
          amt = round2(amt); pass = true; riskAmt = round2(amt * perDollarRisk); riskPct = totalAssets > 0 ? riskAmt / totalAssets * 100 : 0;
        }
      }
      if (pass && num(f.maxDailyBuy) > 0 && amt > num(f.maxDailyBuy)) {
        amt = round2(num(f.maxDailyBuy));
        if (amt < minBuy) { pass = false; gate = 'LIMIT'; message = '单日限购 ¥' + num(f.maxDailyBuy).toFixed(2) + ' 低于最低申购 ¥' + minBuy.toFixed(2) + '，不生成买单'; }
        else { riskAmt = round2(amt * (Math.max(0.01, entry.stopDist / 100) + buyFee + redeemFee + gapBuffer)); riskPct = totalAssets > 0 ? riskAmt / totalAssets * 100 : 0; }
      }
      if (pass) {
        const o = {
          id: today + '|buy|' + f.code + '|rebalance', code: f.code, name: f.name, side: 'buy', type: 'rebalance',
          amount: amt, currentAmount: bw.cur, targetAmount: bw.targetAmt, currentWeight: bw.curW, targetWeight: bw.targetW,
          configuredWeight: bw.w, strategyType: role, status: 'ok', lockReason: '', feeRate: NaN, feeAmount: 0, holdingDays: NaN,
          confidence: entry.confidence, riskAmount: riskAmt, riskPct: riskPct, rr: entry.rr, batchNote: batchNote,
          invalidationRule: invalidationRule(role), profitTargetRule: profitRule(role),
          reason: '风险预算内再平衡买入：' + roleLabel(role) + '策略；' + entry.detail + '；R:R ' + (finite(entry.rr) ? entry.rr.toFixed(2) : '豁免（' + roleLabel(role) + '仓再平衡）') + '；' + batchNote,
          detail: '当前 ' + bw.curW.toFixed(1) + '% → 实际目标 ' + bw.targetW.toFixed(1) + '%（配置 ' + bw.w.toFixed(1) + '% × ' + res.targetRatio.toFixed(2) + '）；目标 ¥' + bw.targetAmt.toFixed(2) + '，本次买入 ¥' + amt.toFixed(2) + '（风险倒推上限与单只/簇/前二/风险贡献上限裁剪，非一次性补齐）；剩余买入预算 ¥' + (cashLeft - amt).toFixed(2) + '；单笔风险 ' + riskPct.toFixed(2) + '%（R=止损+申赎费+跳空）；' + batchNote,
          feeNote: '预估申购费 ' + (buyFee * 100).toFixed(2) + '%（外扣法约 ¥' + round2(buyFeeAmount(f, amt)).toFixed(2) + (feeConfigured(f) ? '，按基金档案费率' : '，费率未配置按默认估算') + '）；C类销售服务费已在净值扣除；15:00 前提交，T+' + confirmDaysOf(f) + ' 确认（份额与费用以确认结果为准）' + (num(f.maxDailyBuy) > 0 && amt >= num(f.maxDailyBuy) - 0.005 ? '；已按单日限购 ¥' + num(f.maxDailyBuy).toFixed(2) + ' 截断' : ''),
          gate: '', blockReason: '', executable: false, diff: bw.diff, klineProxy: klines[f.code] && klines[f.code].proxyLabel ? klines[f.code].proxyLabel : ''
        };
        buys.push(o);
        cashLeft -= amt; buyBudgetLeft -= amt; blockedShowLeft = Math.max(0, buyBudgetLeft); equityGapLeft = Math.max(0, equityGapLeft - amt); riskUsed += riskAmt;
        existingRiskNow += riskAmt; top2Now += amt;
        groupExposure[group] = (groupExposure[group] || 0) + amt;
      } else {
        let blockedAmt = round2(Math.min(bw.diff, Math.max(0, blockedShowLeft)));
        if (blockedAmt <= 0) blockedAmt = 0;
        blockedShowLeft = Math.max(0, blockedShowLeft - blockedAmt);
        blocked.push({
          id: today + '|blocked|buy|' + f.code + '|' + gate, code: f.code, name: f.name, side: 'buy', type: 'rebalance',
          amount: blockedAmt, currentAmount: bw.cur, targetAmount: bw.targetAmt,
          currentWeight: bw.curW, targetWeight: bw.targetW, configuredWeight: bw.w, strategyType: role, confidence: entry.confidence,
          status: 'blocked', gate: gate, blockReason: message, reason: message, batchNote: batchNote,
          detail: '低配差额 ¥' + bw.diff.toFixed(2) + '；目标 ¥' + bw.targetAmt.toFixed(2) + '；当前 ¥' + bw.cur.toFixed(2) + '；按当日买入预算展示上限 ¥' + blockedAmt.toFixed(2) + '；未通过 ' + gate + ' Gate' + (entry.detail ? '；' + entry.detail : ''),
          feeNote: '', lockReason: '', feeRate: NaN, feeAmount: 0, holdingDays: NaN, executable: false, diff: bw.diff,
          invalidationRule: invalidationRule(role), profitTargetRule: profitRule(role)
        });
      }
    });

    // 排序：卖出风控/止损单优先，其次再平衡卖单；买单受 maxOrders 限制
    const okSells = allSells.filter(function (o) { return o.status === 'ok' || o.status === 'preschedule'; });
    const otherSells = allSells.filter(function (o) { return !(o.status === 'ok' || o.status === 'preschedule'); });
    okSells.sort(function (a, b) {
      const pa = a.type === 'short' ? 0 : 1, pb = b.type === 'short' ? 0 : 1;
      if (pa !== pb) return pa - pb;
      return b.amount - a.amount;
    });
    if (okSells.length > pcfg.maxOrders) notices.push('卖单 ' + okSells.length + ' 笔超过单日上限 ' + pcfg.maxOrders + ' 笔：按规则卖单优先全部保留，仅压缩买单笔数');
    const buySlots = Math.max(0, pcfg.maxOrders - okSells.length);
    buys.sort(function (a, b) { return b.amount - a.amount; });
    const okBuys = [];
    buys.forEach(function (o, idx) {
      if (idx < buySlots) okBuys.push(o);
      else {
        o.status = 'blocked'; o.gate = 'MAX_ORDERS';
        o.blockReason = '超过单日最多 ' + pcfg.maxOrders + ' 笔限制（卖单优先占用后剩余买单 ' + buySlots + ' 笔），未列入今日可执行单';
        o.reason = o.blockReason; blocked.push(o);
      }
    });
    const executableOrders = okSells.concat(okBuys);
    executableOrders.forEach(function (o) { o.status = 'ok'; });

    if (!res.actionable) {
      let pre = 0;
      executableOrders.forEach(function (o) { if (o.status === 'ok') { o.status = 'preschedule'; pre++; } });
      res.prescheduleCount = pre;
      if (pre > 0) notices.push('当前不在 14:30–15:00 决策窗口：' + res.windowStatus + '；' + pre + ' 笔订单标记为「预排」，不标注可执行，需在交易日 14:30 后刷新确认');
    }

    executableOrders.forEach(function (o) {
      o.id = o.id || (today + '|' + o.side + '|' + o.code + '|' + o.type);
      res.orders.push(o);
    });
    otherSells.sort(function (a, b) { return b.amount - a.amount; });
    otherSells.forEach(function (o) {
      o.id = o.id || (today + '|' + o.side + '|' + o.code + '|' + o.type);
      res.orders.push(o);
      if (o.status === 'locked') res.lockedCount++;
      else if (o.status === 'review') res.reviewCount++;
    });
    const gateRank = { CONFIG: -1, DATA: 0, DEFENSE: 1, PAUSED: 2, CONFLICT: 2, FEE: 3, COOLDOWN: 3, BUDGET: 4, ENTRY: 5, RR: 6, CAP: 7, LIMIT: 7, RISK: 8, MAX_ORDERS: 9 };
    blocked.sort(function (a, b) {
      const ga = gateRank[a.gate] == null ? 10 : gateRank[a.gate], gb = gateRank[b.gate] == null ? 10 : gateRank[b.gate];
      if (ga !== gb) return ga - gb;
      return b.amount - a.amount;
    });
    res.blockedOrders = blocked.map(function (o) { o.id = today + '|blocked|' + o.side + '|' + o.code + '|' + o.gate; return o; });

    let buySum = 0, sellSum = 0, execCnt = 0, preCnt = 0, lockCnt = 0, reviewCnt = 0;
    res.orders.forEach(function (o) {
      if (o.status === 'ok') { execCnt++; o.executable = true; if (o.side === 'buy') buySum += o.amount; else sellSum += o.amount; }
      else if (o.status === 'preschedule') { preCnt++; o.executable = false; if (o.side === 'buy') buySum += o.amount; else sellSum += o.amount; }
      else if (o.status === 'locked') lockCnt++;
      else if (o.status === 'review') reviewCnt++;
    });
    res.buyTotal = round2(buySum); res.sellTotal = round2(sellSum);
    res.executableCount = execCnt; res.prescheduleCount = preCnt; res.lockedCount = lockCnt; res.reviewCount = reviewCnt;
    res.riskUsedPct = totalAssets > 0 ? riskUsed / totalAssets * 100 : 0;
    res.equityAfter = round2(fundsTotal + res.buyTotal);
    if (res.equityAfter > targetEquity + 0.01) notices.push('内部校验提示：计划买后持仓 ¥' + res.equityAfter.toFixed(2) + ' 超出目标权益 ¥' + targetEquity.toFixed(2) + '，请重算');
    if (preCnt === 0 && execCnt === 0 && lockCnt === 0 && reviewCnt === 0 && res.blockedOrders.length === 0) {
      res.noTradeReason = '未触发再平衡带宽或类型化买卖信号';
    } else if (execCnt === 0 && preCnt === 0) {
      if (lockCnt > 0 && res.blockedOrders.length === 0) res.noTradeReason = '卖单因持有期保护被冻结';
      else if (res.blockedOrders.length > 0) res.noTradeReason = '仅等待：' + res.blockedOrders[0].gate + ' — ' + res.blockedOrders[0].blockReason;
      else res.noTradeReason = '当前无可执行订单';
    } else if (execCnt === 0 && preCnt > 0) {
      res.noTradeReason = '等待交易日 14:30–15:00 决策窗口确认';
    }
    if (execCnt > 0) {
      if (buySum > 0 && sellSum > 0) res.action = 'rebalance';
      else if (buySum > 0) res.action = 'buy';
      else res.action = 'reduce';
    } else res.action = 'wait';

    if (level === 'FAIL') notices.unshift('数据审计 FAIL：' + reasons[0] + '；按防守档处理，全部买单进入未通过区，卖单转人工复核');
    else if (level === 'WARN') notices.unshift('数据审计 WARN：' + reasons[0] + '；仅允许卖出/风控单');
    if (band === '防守' && pcfg.defenseNoBuy) notices.unshift('防守档禁止主动买入（含低配补齐）；当日买入预算仅作上限展示');
    if (budgetBlockReason) notices.splice(Math.min(1, notices.length), 0, '买入预算阻断：' + budgetBlockReason);
    else if (budgetReduced) notices.splice(Math.min(1, notices.length), 0, '买入预算折减：' + budgetReduceReason + '；本次预算 ¥' + res.buyBudget.toFixed(2));
    if (finite(drawdownPct) && drawdownPct >= 5) notices.push('组合自高点回撤 ' + drawdownPct.toFixed(1) + '%：' + (drawdownPct >= 15 ? '熔断，禁止新增买入并冷静 5 个交易日' : (drawdownPct >= 10 ? '暂停新增买入' : '买入预算减半，降杠杆预警')));
    if (circuitText && (!finite(drawdownPct) || drawdownPct < 15)) notices.push(circuitText);
    if (finite(dailyPnlPct) && dailyPnlPct <= -(num(pcfg.dailyLossLimitPct) || 0.02) * 100) notices.push('单日亏损 ' + dailyPnlPct.toFixed(2) + '% 触及 -' + ((num(pcfg.dailyLossLimitPct) || 0.02) * 100).toFixed(0) + '% 限额：今日暂停新增风险');
    if (finite(weeklyPnlPct) && weeklyPnlPct <= -(num(pcfg.weeklyLossLimitPct) || 0.05) * 100) notices.push('本周亏损 ' + weeklyPnlPct.toFixed(2) + '% 触及 -' + ((num(pcfg.weeklyLossLimitPct) || 0.05) * 100).toFixed(0) + '% 限额：买入预算减半');
    if (finite(monthlyPnlPct) && monthlyPnlPct <= -(num(pcfg.monthlyLossLimitPct) || 0.10) * 100) notices.push('本月亏损 ' + monthlyPnlPct.toFixed(2) + '% 触及 -' + ((num(pcfg.monthlyLossLimitPct) || 0.10) * 100).toFixed(0) + '% 限额：暂停新增风险');
    if (blocked.length > 0) notices.push('未通过 Gate 的买单 ' + blocked.length + ' 笔已列入「未通过区」，不会执行；主要限制：' + blocked[0].gate + ' — ' + blocked[0].blockReason);
    if (res.lockedCount > 0) notices.push('有 ' + res.lockedCount + ' 笔卖单因持有未满 ' + pcfg.feeGuardDays + ' 天被冻结（你已开启持有期硬保护；设为 0 可关闭，仅提示赎回费）');
    holdings.forEach(function (f) {
      if (!f.giantRedemptionDate) return;
      const gd = parseDateOnly(f.giantRedemptionDate);
      if (gd && (baseDate.getTime() - gd.getTime()) / 86400000 >= 0 && (baseDate.getTime() - gd.getTime()) / 86400000 <= 30)
        notices.push(f.code + ' ' + f.name + '：' + f.giantRedemptionDate + ' 公告发生巨额赎回，赎回可能延期或按比例确认，卖单请以确认结果为准');
    });
    notices.push('本页只做规则复算，不会向销售平台/券商提交任何订单；请自行到销售平台手动操作。');
    res.notices = notices;
    res.planMutated = planDirty;
    res.pcfg = pcfg;
    return res;
  }

  global.QP = {
    IS_NATIVE: IS_NATIVE,
    getBridge: getBridge,
    num: num, finite: finite, meanFinite: meanFinite, round2: round2, round4: round4, esc: esc,
    fmtFixed: fmtFixed, fmtMoney: fmtMoney, fmtSignedMoney: fmtSignedMoney, fmtPct: fmtPct, fmtInt: fmtInt,
    fmtAmountYi: fmtAmountYi, fmtPrice: fmtPrice, clsOf: clsOf, dateStr: dateStr, timeStr: timeStr,
    datetimeStr: dateTimeStr, parseDateOnly: parseDateOnly, isWeekday: isWeekday, phaseOf: phaseOf,
    beijingNow: beijingNow, beijingDateStr: beijingDateStr,
    minutesOfDay: minutesOfDay,
    normalizeUsCode: normalizeUsCode, tencentSymbol: tencentSymbol,
    nativeFetch: nativeFetch,
    fetchSnapshot: fetchSnapshot, buildPlan: buildPlan,
    searchMarket: searchMarket, fetchQuoteDetail: fetchQuoteDetail,
    parseTencentMap: parseTencentMap, parseTencentLine: parseTencentLine,
    parseSinaQuoteText: parseSinaQuoteText,
    roleLabel: roleLabel, isQdii: isQdii, valuationTypeOf: valuationTypeOf, valuationLabelOf: valuationLabelOf,
    isTradingDay: isTradingDay, addTradingDays: addTradingDays, countTradingDays: countTradingDays, nextTradingDay: nextTradingDay,
    setExtraHolidays: setExtraHolidays, calendarConfirmed: calendarConfirmed, calendarNote: calendarNote,
    confirmDaysOf: confirmDaysOf, estimateConfirmDate: estimateConfirmDate, redemptionArrivalDays: redemptionArrivalDays,
    estimateRedeemArrival: estimateRedeemArrival, settlementDatesText: settlementDatesText, shareClass: shareClass,
    defaultFeeSchedule: defaultFeeSchedule, autoFillFundFees: autoFillFundFees, feeConfigured: feeConfigured,
    parseAnnouncementLimitAmount: parseAnnouncementLimitAmount, classifyFundAnnouncement: classifyFundAnnouncement,
    fetchFundAnnouncementState: fetchFundAnnouncementState, applyFundAnnouncement: applyFundAnnouncement, scopedOnlyAnnouncementTitle: scopedOnlyAnnouncementTitle,
    buyFeeRate: buyFeeRate, buyFeeAmount: buyFeeAmount, feeRateForAge: feeRateForAge, exchangeFeeQuote: exchangeFeeQuote,
    holdingFeeInfo: holdingFeeInfo, feeNoteFor: feeNoteFor, settlementText: settlementText,
    windowStatus: windowStatus, isActionableWindow: isActionableWindow, findFundMeta: findFundMeta,
    resolveProxy: resolveProxy, analyzeBars: analyzeBars,
    fetchKline: fetchKline, smaSeries: smaSeries, emaSeries: emaSeries, macdSeries: macdSeries, rsiAt: rsiAt, atrAt: atrAt,
    // 供 Node 共享测试调用的纯函数（不影响 App 运行）
    __test: {
      validBand: validBand, bandRank: bandRank, scoreCoverageOf: scoreCoverageOf, resolveConfirmedBand: resolveConfirmedBand,
      fixedDaysFromPct: fixedDaysFromPct, chooseAutoDays: chooseAutoDays, resolveBatch: resolveBatch,
      buildBuyBudgetV4: buildBuyBudgetV4, batchModeLabel: batchModeLabel, evaluateEntry: evaluateEntry,
      stopDecision: stopDecision, roleOf: roleOf, holdingFeeInfo: holdingFeeInfo, countTradingDays: countTradingDays
    }
  };
})(window);
