/* 枢机 QuantPivot Android — 研究模块：信号中心 / 策略回测（防过拟合）/ 资讯 / 基金前十大穿透
 * 全部在手机本机计算；回测为固定参数规则验证，不构成投资建议。
 */
(function (global) {
  'use strict';
  const Q = global.QP;

  function finite(v) { return typeof v === 'number' && Number.isFinite(v); }
  function cleanText(s) {
    return String(s == null ? '' : s).replace(/<[^>]+>/g, ' ').replace(/&nbsp;/g, ' ').replace(/&amp;/g, '&')
      .replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&#39;/g, "'").replace(/&quot;/g, '"')
      .replace(/\s+/g, ' ').trim();
  }
  function maxDD(a, from, to) {
    if (!a || from < 0 || to >= a.length || from > to) return NaN;
    let peak = a[from], dd = 0;
    for (let i = from; i <= to; i++) {
      if (a[i] > peak) peak = a[i];
      if (peak > 0) { const d = (peak - a[i]) / peak * 100; if (d > dd) dd = d; }
    }
    return dd;
  }
  function std(arr) {
    if (!arr || arr.length < 2) return NaN;
    let sum = 0; for (let i = 0; i < arr.length; i++) sum += arr[i];
    const mean = sum / arr.length; let v = 0;
    for (let i = 0; i < arr.length; i++) { const d = arr[i] - mean; v += d * d; }
    return Math.sqrt(v / (arr.length - 1));
  }

  // 与桌面 Quant.Backtest 同口径：三套固定策略参数、T+1 收盘信号次日收盘执行；手续费与样本切分由调用方传入
  function backtestBarDateMs(s) {
    const raw = String(s || '').replace(/[^0-9]/g, '');
    if (raw.length < 8) return NaN;
    const y = Number(raw.slice(0, 4)), m = Number(raw.slice(4, 6)), d = Number(raw.slice(6, 8));
    if (!finite(y) || !finite(m) || !finite(d)) return NaN;
    return Date.UTC(y, m - 1, d);
  }
  function backtestFeeCfg(feeRate, feeModel) {
    const fm = feeModel && typeof feeModel === 'object' ? feeModel : {};
    const mode = fm.mode === 'fund' ? 'fund' : 'simple';
    function rate(v, def) { const n = Number(v); return (finite(n) && n >= 0 && n <= 0.5) ? n : def; }
    const simpleRate = rate(fm.feeRate != null ? fm.feeRate : feeRate, 0.0025);
    const out = {
      mode: mode,
      feeRate: simpleRate,
      buyFeeRate: rate(fm.buyFeeRate, 0.0015),
      redeemLt7: rate(fm.redeemLt7, 0.015),
      redeemLt30: rate(fm.redeemLt30, 0.01),
      redeemLt180: rate(fm.redeemLt180, 0.005),
      redeemGe180: rate(fm.redeemGe180, 0)
    };
    return out;
  }
  function backtestRedeemRate(days, cfg) {
    if (!finite(days) || days < 0) days = 0;
    if (days < 7) return cfg.redeemLt7;
    if (days < 30) return cfg.redeemLt30;
    if (days < 180) return cfg.redeemLt180;
    return cfg.redeemGe180;
  }
  function backtest(bars, strategy, feeRate, splitRatio, feeModel) {
    const res = { ok: false, error: '', strategy: strategy || '趋势波段' };
    const clean = (bars || []).filter(function (b) { return b && finite(b.close) && finite(b.high) && finite(b.low) && String(b.date || '').length >= 8; });
    if (clean.length < 40) { res.error = 'K线不足 40 根，无法回测'; return res; }
    const n = clean.length;
    const cfg = backtestFeeCfg(feeRate, feeModel);
    let ratio = Number(splitRatio);
    if (!finite(ratio) || ratio <= 0 || ratio >= 1) ratio = 0.7;
    ratio = Math.max(0.5, Math.min(0.85, ratio));
    const c = clean.map(function (b) { return b.close; });
    const ma10 = Q.smaSeries(c, 10), ma20 = Q.smaSeries(c, 20);
    const macd = Q.macdSeries(c), hist = macd.hist;
    let cash = 1.0, shares = 0, entry = 0, entryCost = 0, entryDay = NaN, holding = false;
    const eq = [], bh = [];
    let trades = 0, wins = 0, closed = 0;
    let totalFee = 0, buyFeeTotal = 0, sellFeeTotal = 0;
    const startClose = c[0];
    for (let i = 0; i < n; i++) {
      if (i >= 21) {
        const p = i - 1;
        let prevBuy = false, prevSell = false;
        if (res.strategy === '20日突破') {
          let hh = -Infinity;
          for (let x = p - 20; x < p; x++) if (clean[x].high > hh) hh = clean[x].high;
          prevBuy = c[p] > hh;
          prevSell = finite(ma10[p]) && c[p] < ma10[p];
        } else if (res.strategy === '回踩均线') {
          prevBuy = finite(ma20[p]) && finite(ma10[p]) && c[p] > ma20[p] && clean[p].low <= ma10[p] * 1.005 && c[p] >= ma10[p];
          prevSell = finite(ma20[p]) && c[p] < ma20[p];
        } else {
          prevBuy = finite(ma20[p]) && finite(hist[p]) && c[p] > ma20[p] && hist[p] > 0 && !(finite(ma20[p - 1]) && finite(hist[p - 1]) && c[p - 1] > ma20[p - 1] && hist[p - 1] > 0);
          prevSell = finite(ma20[p]) && (c[p] < ma20[p] || (finite(hist[p]) && hist[p] < 0));
        }
        if (!holding && prevBuy) {
          const before = cash;
          let net = before, fee = 0;
          if (cfg.mode === 'fund') {
            // 外扣法：净申购金额 = 申购金额 / (1 + 申购费率)
            net = before / (1 + cfg.buyFeeRate);
            fee = before - net;
          } else {
            fee = before * cfg.feeRate;
            net = before - fee;
          }
          shares = net / c[i];
          cash = 0; entry = c[i]; entryCost = before;
          entryDay = backtestBarDateMs(clean[i].date);
          buyFeeTotal += fee; totalFee += fee;
          holding = true; trades++;
        } else if (holding && prevSell && i > 0) {
          const gross = shares * c[i];
          let fee = 0;
          if (cfg.mode === 'fund') {
            const day = backtestBarDateMs(clean[i].date);
            const held = (finite(entryDay) && finite(day)) ? Math.max(0, Math.floor((day - entryDay) / 86400000)) : NaN;
            fee = gross * backtestRedeemRate(held, cfg);
          } else {
            fee = gross * cfg.feeRate;
          }
          const proceeds = gross - fee;
          if (proceeds > entryCost) wins++;
          closed++; cash = proceeds; shares = 0; holding = false; trades++;
          sellFeeTotal += fee; totalFee += fee;
        }
      }
      eq.push(holding ? shares * c[i] : cash);
      bh.push(c[i] / startClose);
    }
    res.days = n; res.trades = trades;
    res.totalReturn = (eq[n - 1] - 1) * 100;
    res.benchReturn = (bh[n - 1] - 1) * 100;
    res.annReturn = (Math.pow(Math.max(0.0001, eq[n - 1]), 252.0 / Math.max(1, n - 21)) - 1) * 100;
    res.maxDrawdown = maxDD(eq, 0, n - 1);
    res.benchMaxDrawdown = maxDD(bh, 0, n - 1);
    const rets = [];
    for (let i = 1; i < n; i++) if (eq[i - 1] > 0) rets.push(eq[i] / eq[i - 1] - 1);
    const sd = std(rets);
    res.sharpe = (!finite(sd) || sd < 1e-9) ? NaN : (res.annReturn - 1.5) / (sd * Math.sqrt(252) * 100);
    res.winRate = closed > 0 ? wins / closed * 100 : NaN;
    // 样本切分默认 70/30，可在回测设置中自定义；不做任何参数寻优
    let split = Math.floor(n * ratio);
    if (split < 25) split = 25;
    if (split > n - 8) split = n - 8;
    if (split > 0 && split < n) {
      res.hasOos = true; res.splitDay = split;
      res.isReturn = (eq[split - 1] - 1) * 100;
      res.isBenchReturn = (bh[split - 1] - 1) * 100;
      res.oosReturn = (eq[n - 1] / eq[split - 1] - 1) * 100;
      res.oosBenchReturn = (bh[n - 1] / bh[split - 1] - 1) * 100;
      res.isMaxDrawdown = maxDD(eq, 0, split - 1);
      res.oosMaxDrawdown = maxDD(eq, split - 1, n - 1);
    }
    res.equity = eq; res.bench = bh; res.ok = true;
    res.feeMode = cfg.mode;
    res.feeRate = cfg.feeRate;
    res.buyFeeRate = cfg.buyFeeRate;
    res.redeemLt7 = cfg.redeemLt7;
    res.redeemLt30 = cfg.redeemLt30;
    res.redeemLt180 = cfg.redeemLt180;
    res.redeemGe180 = cfg.redeemGe180;
    res.totalFeePct = totalFee * 100;
    res.buyFeeTotalPct = buyFeeTotal * 100;
    res.sellFeeTotalPct = sellFeeTotal * 100;
    res.splitPct = Math.round(ratio * 100);
    res.range = clean[0].date + ' ~ ' + clean[n - 1].date;
    return res;
  }

  function signalAction(t) {
    if (!t || !t.ok) return '—';
    if (finite(t.ma20) && finite(t.macdHist) && t.close < t.ma20 && t.macdHist < 0) return '技术转弱';
    if (finite(t.rsi14) && t.rsi14 > 75) return '过热提示';
    if (finite(t.drawFromHigh20) && t.drawFromHigh20 < -5 && finite(t.ma10) && t.close < t.ma10) return '回撤提示';
    if (finite(t.ma20) && finite(t.macdHist) && t.close > t.ma20 && t.macdHist > 0) return '趋势偏多';
    return '观察';
  }

  function signalSummary(t, action) {
    if (!t || !t.ok) return '';
    if (action === '技术转弱') return '收盘 ' + t.close.toFixed(2) + ' < MA20 ' + t.ma20.toFixed(2) + '，MACD 绿柱，技术面转弱（仅观察，以今日操作单为准）';
    if (action === '过热提示' && finite(t.rsi14) && t.rsi14 > 75) return 'RSI14 ' + t.rsi14.toFixed(1) + ' 处于超买区（>75），短线过热提示（不构成买卖或减仓指令）';
    if (action === '回撤提示') return '较20日高点回撤 ' + t.drawFromHigh20.toFixed(1) + '%，收盘跌破 MA10，短线回撤提示（不构成买卖或减仓指令）';
    if (action === '趋势偏多') return '收盘 ' + t.close.toFixed(2) + ' > MA20 ' + t.ma20.toFixed(2) + '，MACD 红柱，趋势偏多（仅观察）';
    return '均线附近整理，多空信号不充分，继续观察；以今日操作单为准';
  }

  function targetFromItem(it, idx) {
    const market = String(it.market || '').toLowerCase();
    const code = String(it.code || '');
    if (!code) return null;
    if (market === 'sh') return { key: 'sh' + code, label: it.typeLabel || 'A股', secid: '1.' + code, sina: 'sh' + code, sym: 'sh' + code, code: code, name: it.name || code };
    if (market === 'sz') return { key: 'sz' + code, label: it.typeLabel || 'A股', secid: '0.' + code, sina: 'sz' + code, sym: 'sz' + code, code: code, name: it.name || code };
    if (market === 'bj') return { key: 'bj' + code, label: it.typeLabel || '北交所', secid: '0.' + code, sina: 'bj' + code, sym: 'bj' + code, code: code, name: it.name || code };
    if (market === 'jj') {
      const px = Q.resolveProxy(it);
      if (!px) return { key: 'jj_' + code, label: it.typeLabel || '场外基金', code: code, name: it.name || code, unsupported: '场外基金缺少 ETF/指数代理：请在持仓中配置跟踪 ETF 或代理 K 线后再扫描' };
      return { key: 'proxy_' + px.code, label: '基金代理 · ' + it.name, secid: px.secid, sina: px.sina, sym: px.sym, code: px.code, name: (px.label || (it.name + ' 代理')), proxyFor: it.code };
    }
    if (market === 'us') return { key: 'us' + code, label: '美股', code: code, name: it.name || code, unsupported: '美股个股 K 线暂未接入手机端，可在行情页查看实时报价' };
    return null;
  }

  // 研究池（自定义标的列表）：每项 {code,name,market,kind,typeLabel,可选 etfCode/proxyCode/proxyLabel/etfName/indexName}
  function buildSignalTargets(config, pool) {
    const out = [], seen = {};
    function add(t) { if (t && !seen[t.key]) { seen[t.key] = true; out.push(t); } }
    const holdings = (config && config.holdings) || [];
    (pool || []).forEach(function (w) {
      if (!w || !w.code) return;
      let it = Object.assign({}, w);
      if (String(it.market || '').toLowerCase() === 'jj') {
        const h = holdings.filter(function (x) { return x && String(x.code) === String(it.code); })[0];
        if (h) {
          it = Object.assign({}, h, it);
          ['etfCode', 'proxyCode', 'proxyLabel', 'etfName', 'indexName', 'group', 'name'].forEach(function (k) {
            if (!it[k] && h[k]) it[k] = h[k];
          });
        }
        it.market = 'jj';
        it.typeLabel = it.typeLabel || '场外基金';
      }
      add(targetFromItem(it, out.length));
    });
    return out;
  }

  async function mapLimit(items, limit, fn) {
    const out = new Array(items.length); let cur = 0;
    async function worker() {
      while (cur < items.length) { const i = cur++; out[i] = await fn(items[i], i); }
    }
    const ws = []; const n = Math.min(limit, items.length);
    for (let i = 0; i < n; i++) ws.push(worker());
    await Promise.all(ws);
    return out;
  }

  async function scanTargets(targets) {
    return mapLimit(targets || [], 3, async function (t) {
      const base = { key: t.key, code: t.code, name: t.name, label: t.label, proxyFor: t.proxyFor || '' };
      if (t.unsupported) return Object.assign(base, { ok: false, error: t.unsupported });
      try {
        const kl = await Q.fetchKline(t.secid, t.sina, t.sym, 180);
        if (!kl || !kl.bars || !kl.bars.length) throw new Error((kl && kl.error) || 'K线为空');
        const tech = Q.analyzeBars(kl.bars);
        if (!tech.ok) throw new Error(tech.error || '指标计算失败');
        const action = signalAction(tech);
        return Object.assign(base, {
          ok: true, source: kl.source || '', bars: tech.bars, date: tech.date,
          score: Math.round(tech.score), rating: tech.score >= 70 ? '偏多' : (tech.score <= 40 ? '偏空' : '中性'),
          action: action, price: tech.close, rsi14: tech.rsi14, ma20: tech.ma20, macdHist: tech.macdHist,
          reason: signalSummary(tech, action)
        });
      } catch (e) {
        return Object.assign(base, { ok: false, error: String((e && e.message) || e) });
      }
    });
  }

  async function fetchNews() {
    try {
      const r = await Q.nativeFetch('https://np-listapi.eastmoney.com/comm/web/getFastNewsList?client=web&biz=web_724&fastColumn=102&sortEnd=&pageSize=40&req_trace=' + Date.now(), { headers: { Referer: 'https://kuaixun.eastmoney.com/' }, charset: 'UTF-8', timeout: 10000 });
      if (r.ok) {
        const j = JSON.parse(r.body);
        const list = (((j || {}).data || {}).fastNewsList) || [];
        const items = [];
        list.forEach(function (d) {
          if (!d) return;
          let title = cleanText(d.title), summary = cleanText(d.summary);
          if (!title) title = summary.slice(0, 42);
          if (!title) return;
          if (summary.charAt(0) === '【') { const e = summary.indexOf('】'); if (e > 1 && e < 80) summary = summary.slice(e + 1).trim(); }
          items.push({ id: 'em' + (d.code || title), title: title, summary: summary || title, time: String(d.showTime || ''), source: '东方财富 快讯', url: d.code ? ('https://finance.eastmoney.com/a/' + d.code + '.html') : 'https://kuaixun.eastmoney.com/' });
        });
        if (items.length) return { ok: true, source: '东方财富 快讯', items: items };
      }
    } catch (e) { /* fallback */ }
    try {
      const r2 = await Q.nativeFetch('https://zhibo.sina.com.cn/api/zhibo/feed?page=1&page_size=40&zhibo_id=152&tag_id=0&direction=0', { headers: { Referer: 'https://finance.sina.com.cn/' }, charset: 'UTF-8', timeout: 10000 });
      if (r2.ok) {
        const j2 = JSON.parse(r2.body);
        const list = ((((j2 || {}).result || {}).data || {}).feed || {}).list || [];
        const items = [];
        list.forEach(function (d) {
          if (!d) return;
          const text = cleanText(d.rich_text); if (!text) return;
          let title = text.slice(0, 40), summary = text;
          if (text.charAt(0) === '【') { const e = text.indexOf('】'); if (e > 1 && e < 70) { title = text.slice(1, e).trim(); summary = text.slice(e + 1).trim() || text; } }
          let url = String(d.docurl || '').trim();
          if (!url) { const m = String(d.ext || '').match(/"docurl":"([^"]+)"/); if (m) url = m[1].replace(/\\\//g, '/'); }
          items.push({ id: 'sina' + (d.id || title), title: title, summary: summary, time: String(d.create_time || ''), source: '新浪财经 7×24', url: url || 'https://finance.sina.com.cn/7x24/' });
        });
        if (items.length) return { ok: true, source: '新浪财经 7×24', items: items };
      }
    } catch (e2) { /* ignore */ }
    return { ok: false, error: '资讯源暂不可用（网络受限或接口限流），稍后重试', items: [] };
  }

  function parseFundTop10(text) {
    const out = { ok: false, cutoff: '', items: [], error: '' };
    const raw = String(text || '');
    const cm = raw.match(/截止至[\s\S]{0,120}?(\d{4}-\d{2}-\d{2})/);
    if (cm) out.cutoff = cm[1];
    const rows = raw.match(/<tr[\s\S]*?<\/tr>/g) || [];
    rows.forEach(function (row) {
      const cells = (row.match(/<td[^>]*>([\s\S]*?)<\/td>/g) || []).map(function (c) { return cleanText(c); });
      if (cells.length < 7) return;
      const code = /^\d{6}$/.test(cells[1]) ? cells[1] : '';
      const name = cells[2] || '';
      if (!code || !name) return;
      const wRaw = cells[6].replace(/%/g, '');
      const weight = Number(wRaw);
      if (!Number.isFinite(weight)) return;
      out.items.push({ code: code, name: name, weight: weight });
    });
    if (out.items.length) { out.ok = true; out.items = out.items.slice(0, 10); }
    else out.error = '未获取到前十大持仓（基金季报可能尚未披露）';
    return out;
  }

  async function fetchFundTop10(code) {
    try {
      const url = 'https://fundf10.eastmoney.com/FundArchivesDatas.aspx?type=jjcc&code=' + encodeURIComponent(code) + '&topline=10';
      const r = await Q.nativeFetch(url, { headers: { Referer: 'https://fundf10.eastmoney.com/' }, charset: 'UTF-8', timeout: 12000 });
      if (!r.ok) throw new Error('HTTP ' + r.status);
      const parsed = parseFundTop10(r.body);
      if (!parsed.ok) return parsed;
      let sum = 0, max = 0;
      parsed.items.forEach(function (it) { sum += it.weight; if (it.weight > max) max = it.weight; });
      parsed.sumWeight = sum; parsed.maxWeight = max;
      return parsed;
    } catch (e) {
      return { ok: false, cutoff: '', items: [], error: '前十大穿透获取失败：' + String((e && e.message) || e) };
    }
  }

  global.QPResearch = {
    backtest: backtest, scanTargets: scanTargets, buildSignalTargets: buildSignalTargets, signalAction: signalAction,
    fetchNews: fetchNews, fetchFundTop10: fetchFundTop10, parseFundTop10: parseFundTop10
  };
})(window);
