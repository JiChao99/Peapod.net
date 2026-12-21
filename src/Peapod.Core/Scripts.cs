namespace Peapod.Core;

/// <summary>
/// 注入到被测页面的脚本：捕获预载、锚点解析、回放、诊断收集器。
/// 对应 Go 版 scripts.go；桥接从 window.mygo.call 换成 AwAUI 的 window.awaui.postMessage。
/// </summary>
public static class Scripts
{
    /// <summary>
    /// 注入到每个访客页面、位于其自身脚本之前。主页面上的可信用户操作被捕获并通过
    /// window.awaui.postMessage 发回宿主。回放中的操作会置 window.__syncReplaying，
    /// 捕获监听器据此忽略它们。
    /// </summary>
    public static string CapturePreload(string pageId)
    {
        var quoted = System.Text.Json.JsonSerializer.Serialize(pageId);
        return $$"""
        (() => {
          const PAGE_ID = {{quoted}};
          const TYPES = ['click', 'input', 'change', 'select', 'scroll', 'submit'];
          const VALUE_TYPES = new Set(['text','search','email','url','tel','number','range','date','month','week','time','datetime-local','color']);
          const MAX_SEL = 2048;
          const MAX_VAL = 10000;

          // 原生 alert/confirm/prompt 记录为弹窗证据；回放期间返回默认答案避免阻塞。
          const clipDialog = (value, limit) => {
            const text = String(value == null ? '' : value);
            return text.length > limit ? text.slice(0, limit) : text;
          };
          const reportDialog = (kind, message, value) => {
            try {
              if (window.awaui && typeof window.awaui.postMessage === 'function') {
                window.awaui.postMessage(JSON.stringify({
                  type: 'dialog', pageId: PAGE_ID, kind,
                  text: clipDialog(message, 4000),
                  value: kind === 'prompt' ? clipDialog(value, 200) : ''
                }));
              }
            } catch {}
          };
          const wrapNativeDialog = (name, kind) => {
            const orig = window[name];
            if (typeof orig !== 'function') return;
            try {
              window[name] = function (message) {
                const fallback = arguments.length > 1 ? arguments[1] : '';
                reportDialog(kind, message, fallback);
                if (window.__syncReplaying) {
                  if (kind === 'confirm') return true;
                  if (kind === 'prompt') return arguments.length > 1 && fallback != null ? String(fallback) : null;
                  return undefined;
                }
                return orig.apply(window, arguments);
              };
            } catch {}
          };
          wrapNativeDialog('alert', 'alert');
          wrapNativeDialog('confirm', 'confirm');
          wrapNativeDialog('prompt', 'prompt');

          function escapeIdentifier(value) {
            if (typeof CSS !== 'undefined' && typeof CSS.escape === 'function') return CSS.escape(value);
            let escaped = '';
            const input = String(value);
            for (let i = 0; i < input.length;) {
              const cp = input.codePointAt(i);
              const ch = String.fromCodePoint(cp);
              const pos = i;
              i += cp > 0xffff ? 2 : 1;
              if (cp === 0) escaped += '\\fffd ';
              else if ((cp >= 1 && cp <= 31) || cp === 127 || (pos === 0 && cp >= 48 && cp <= 57) || (pos === 1 && cp >= 48 && cp <= 57 && input[0] === '-')) escaped += '\\' + cp.toString(16) + ' ';
              else if (pos === 0 && ch === '-' && input.length === 1) escaped += '\\-';
              else if (cp >= 128 || ch === '-' || ch === '_' || /[a-zA-Z0-9]/.test(ch)) escaped += ch;
              else escaped += '\\' + ch;
            }
            return escaped;
          }

          function escapeString(value) {
            return String(value).replace(/[\\"\0\n\r\f]/g, (c) => {
              switch (c) {
                case '\\': return '\\\\';
                case '"': return '\\"';
                case '\0': return '\\fffd ';
                case '\n': return '\\a ';
                case '\r': return '\\d ';
                default: return '\\c ';
              }
            });
          }

          function uniqueAnchor(selector, target, type) {
            if (!selector || selector.length > MAX_SEL) return null;
            try {
              const matches = document.querySelectorAll(selector);
              return matches.length === 1 && matches[0] === target ? { type, selector } : null;
            } catch { return null; }
          }

          function buildAnchor(target) {
            if (!target || target.nodeType !== 1) return null;
            if (target.id) {
              const a = uniqueAnchor('#' + escapeIdentifier(target.id), target, 'id');
              if (a) return a;
            }
            const name = target.getAttribute && target.getAttribute('name');
            if (name) {
              const a = uniqueAnchor('[name="' + escapeString(name) + '"]', target, 'name');
              if (a) return a;
            }
            const segments = [];
            let current = target;
            while (current && current.nodeType === 1) {
              const tag = String(current.localName || current.tagName || '').toLowerCase();
              if (!/^[a-z][a-z0-9-]*$/.test(tag)) return null;
              let segment = tag;
              const parent = current.parentElement;
              if (parent) {
                const siblings = Array.from(parent.children || []).filter((s) => String(s.localName || s.tagName || '').toLowerCase() === tag);
                const index = siblings.indexOf(current);
                if (index < 0) return null;
                if (siblings.length > 1) segment += ':nth-of-type(' + (index + 1) + ')';
              }
              segments.unshift(segment);
              current = parent;
            }
            return uniqueAnchor(segments.join(' > '), target, 'css');
          }

          function captureOperation(event) {
            if (!event || !event.isTrusted || TYPES.indexOf(event.type) < 0) return null;
            let target = event.target;
            if (event.type === 'scroll' && (target === document || target === window)) {
              target = document.scrollingElement || document.documentElement;
            }
            const anchor = buildAnchor(target);
            if (!anchor) return null;
            const tag = String(target.tagName || '').toLowerCase();
            const inputType = String(target.type || '').toLowerCase();
            if (tag === 'input' && (inputType === 'password' || inputType === 'file')) return null;

            const operation = {
              type: event.type,
              anchor,
              timestamp: Number.isFinite(event.timeStamp) ? event.timeStamp : Date.now(),
            };
            if (event.type === 'input' || event.type === 'change' || event.type === 'select') {
              if (tag === 'input' && (inputType === 'checkbox' || inputType === 'radio') && typeof target.checked === 'boolean') {
                operation.checked = target.checked;
              } else if (tag === 'select' || tag === 'textarea' || (tag === 'input' && VALUE_TYPES.has(inputType))) {
                const value = target.value;
                if (typeof value === 'string' && value.length <= MAX_VAL) operation.value = value;
                else if (typeof value === 'number' && Number.isFinite(value)) operation.value = value;
              }
            }
            if (event.type === 'scroll') {
              const scrollX = Number.isFinite(target.scrollLeft) ? target.scrollLeft : window.scrollX;
              const scrollY = Number.isFinite(target.scrollTop) ? target.scrollTop : window.scrollY;
              if (Number.isFinite(scrollX)) operation.scrollX = scrollX;
              if (Number.isFinite(scrollY)) operation.scrollY = scrollY;
            }
            return operation;
          }

          // 同一次滚动会同时到达 document 与 window 的捕获监听器，记住已处理的事件，
          // 让一次用户滚动只被捕获、只被镜像一次。
          const seenEvents = new WeakSet();
          const HIGH_FREQ = new Set(['input', 'scroll']);
          const post = (payload) => {
            if (!window.awaui || typeof window.awaui.postMessage !== 'function') return;
            try { window.awaui.postMessage(JSON.stringify(payload)); } catch {}
          };
          let pending = null;
          let scheduled = false;
          const flush = () => {
            scheduled = false;
            const batch = pending;
            pending = null;
            if (!batch || window.__syncReplaying) return;
            for (const byType of batch.values()) {
              for (const event of byType.values()) {
                if (event.type === 'scroll' && window.__syncReplayScrollUntil && Date.now() < window.__syncReplayScrollUntil) continue;
                const operation = captureOperation(event);
                if (operation) post({ pageId: PAGE_ID, operation });
              }
            }
          };
          const schedule = () => {
            if (scheduled) return;
            scheduled = true;
            if (typeof requestAnimationFrame === 'function') requestAnimationFrame(flush);
            else setTimeout(flush, 16);
          };
          const capture = (event) => {
            if (seenEvents.has(event)) return;
            seenEvents.add(event);
            if (window.__syncReplaying) return;
            // 回放的 scroll 事件会在 eval 返回之后的队列任务里触发，且 isTrusted 仍为真。
            // 在该事件落地前压住捕获，否则回放会作为访客操作回流。
            if (event.type === 'scroll' && window.__syncReplayScrollUntil && Date.now() < window.__syncReplayScrollUntil) return;
            // input / scroll 可能每帧多次：按目标+类型合并到下一帧只发最新状态，
            // 避免连续滚动/输入把宿主队列和跟随页回放打满；离散事件会先冲刷待发项以保持顺序。
            if (HIGH_FREQ.has(event.type)) {
              let target = event.target;
              if (event.type === 'scroll' && (target === document || target === window)) {
                target = document.scrollingElement || document.documentElement;
              }
              if (!target) return;
              if (!pending) pending = new Map();
              let byType = pending.get(target);
              if (!byType) { byType = new Map(); pending.set(target, byType); }
              byType.set(event.type, event);
              schedule();
              return;
            }
            if (pending) flush();
            const operation = captureOperation(event);
            if (operation) post({ pageId: PAGE_ID, operation });
          };
          for (const type of TYPES) document.addEventListener(type, capture, true);
          window.addEventListener('scroll', capture, true);
        })();
        """;
    }

    /// <summary>
    /// 同步检查锚点：恰好匹配返回 {found:true}，多个匹配返回 AMBIGUOUS，零个返回 PENDING
    /// （由宿主侧轮询直到预算用尽），选择器非法返回 INVALID_LOCATOR。
    /// 不使用 await —— WebKitGTK 的 evaluate_javascript 对返回 Promise 的脚本报错。
    /// </summary>
    public static string ResolveScript(string anchorJson) => ResolveTemplate
        .Replace(AnchorPlaceholder, anchorJson);

    private const string AnchorPlaceholder = "__PEAPOD_ANCHOR__";

    private const string ResolveTemplate = """
        (() => {
            const anchor = __PEAPOD_ANCHOR__;
            let matches;
            try { matches = document.querySelectorAll(anchor.selector); }
            catch { return { errorCode: 'INVALID_LOCATOR' }; }
            if (matches.length === 1) return { found: true };
            if (matches.length > 1) return { errorCode: 'AMBIGUOUS' };
            return { errorCode: 'PENDING' };
          })();
        """;

    /// <summary>在唯一锚定元素上执行操作；置 window.__syncReplaying 使页面自己的捕获监听器忽略合成事件。</summary>
    public static string ReplayScript(string operationJson) => ReplayTemplate
        .Replace(OperationPlaceholder, operationJson);

    private const string OperationPlaceholder = "__PEAPOD_OPERATION__";

    private const string ReplayTemplate = """
        (() => {
            const operation = __PEAPOD_OPERATION__;
            window.__syncReplaying = true;
            try {
              const matches = document.querySelectorAll(operation.anchor.selector);
              if (matches.length !== 1) throw new Error(matches.length ? 'AMBIGUOUS' : 'NOT_FOUND');
              const target = matches[0];
              // 与捕获过滤器一致：宿主注入的操作（MCP）可能指向访客过滤器从未见过的
              // 密码/文件输入，这里同样拒绝回放。
              const tag = String(target.tagName || '').toLowerCase();
              const inputType = String(target.type || '').toLowerCase();
              if (tag === 'input' && (inputType === 'password' || inputType === 'file')) {
                return { completed: false, errorCode: 'SENSITIVE' };
              }
              const dispatch = (type) => target.dispatchEvent(new Event(type, { bubbles: true }));
              if (operation.type === 'click') {
                target.click();
              } else if (operation.type === 'input' || operation.type === 'change' || operation.type === 'select') {
                if (typeof operation.checked === 'boolean') target.checked = operation.checked;
                else if (Object.prototype.hasOwnProperty.call(operation, 'value')) target.value = operation.value;
                dispatch('input');
                dispatch('change');
                if (operation.type === 'select') dispatch('select');
              } else if (operation.type === 'scroll') {
                // eval 之后滚动事件才会由 UA 在更晚的任务里派发，仍带 isTrusted（见捕获逻辑），
                // 因此继续压住滚动捕获 500ms。
                window.__syncReplayScrollUntil = Date.now() + 500;
                target.scrollTo({
                  left: typeof operation.scrollX === 'number' ? operation.scrollX : target.scrollLeft,
                  top: typeof operation.scrollY === 'number' ? operation.scrollY : target.scrollTop,
                  behavior: 'instant',
                });
              } else if (operation.type === 'submit') {
                if (target.tagName && target.tagName.toLowerCase() === 'form' && typeof target.requestSubmit === 'function') {
                  target.requestSubmit();
                } else if (typeof target.click === 'function') {
                  target.click();
                }
              }
              return { completed: true };
            } finally {
              window.__syncReplaying = false;
            }
          })();
        """;

    /// <summary>注入脚本桥：提供 window.peapod.emit 事件上报（限流）并在文档开始执行用户脚本。</summary>
    public static string InjectedPreload(string pageId, string script)
    {
        if (string.IsNullOrWhiteSpace(script))
        {
            return string.Empty;
        }
        var pageIdJson = System.Text.Json.JsonSerializer.Serialize(pageId);
        var sourceJson = System.Text.Json.JsonSerializer.Serialize(script);
        return $$"""
        (() => {
          const PAGE_ID = {{pageIdJson}};
          const INJECT_SOURCE = {{sourceJson}};
          const MAX_PAYLOAD = 4000;
          let tokens = 50;
          let tokenAt = Date.now();
          const takeToken = () => {
            const now = Date.now();
            tokens = Math.min(50, tokens + (now - tokenAt) * 20 / 1000);
            tokenAt = now;
            if (tokens < 1) return false;
            tokens--;
            return true;
          };
          const clip = (s, max) => {
            const text = String(s ?? '');
            return text.length <= max ? text : text.slice(0, max);
          };
          try {
            const peapod = window.peapod || (window.peapod = {});
            peapod.pageId = PAGE_ID;
            peapod.emit = function(name, payload) {
              if (!takeToken()) return Promise.resolve(false);
              let text;
              try {
                text = JSON.stringify(payload === undefined ? null : payload);
                if (!text) text = 'null';
                if (text.length > MAX_PAYLOAD) text = text.slice(0, MAX_PAYLOAD);
              } catch (_) {
                text = JSON.stringify({ error: 'payload is too large or not serializable' });
              }
              try {
                if (window.awaui && typeof window.awaui.postMessage === 'function') {
                  window.awaui.postMessage(JSON.stringify({
                    type: 'injectedEvent',
                    pageId: PAGE_ID,
                    name: clip(name === undefined || name === null || name === '' ? 'event' : String(name), 64),
                    payload: clip(text, MAX_PAYLOAD)
                  }));
                  return Promise.resolve(true);
                }
              } catch (_) {}
              return Promise.resolve(false);
            };
          } catch (err) {
            console.error('[Peapod inject bridge]', err);
          }
          try {
            const factory = new Function('return (async () => {\n' + INJECT_SOURCE + '\n})();\n//# sourceURL=peapod-inject.js');
            Promise.resolve(factory()).catch((err) => console.error('[Peapod inject]', err));
          } catch (err) {
            console.error('[Peapod inject]', err);
          }
        })();
        """;
    }

    /// <summary>仅允许操作主页面时注入到跟随页的拦截层：阻断可信用户输入，但放行脚本回放。</summary>
    public static string PrimaryOnlyGuard(string label)
    {
        var labelJson = System.Text.Json.JsonSerializer.Serialize(label);
        return $$"""
        (() => {
          try {
            if (window.__peapodPrimaryOnly) return;
            window.__peapodPrimaryOnly = true;
            const BLOCK = ['click','dblclick','mousedown','mouseup','mousemove','pointerdown','pointerup','pointermove','wheel','touchstart','touchmove','keydown','keypress','keyup','beforeinput','input','change','submit','contextmenu','dragstart'];
            const guard = (e) => {
              if (e && e.isTrusted) {
                e.preventDefault();
                e.stopImmediatePropagation();
              }
            };
            for (const type of BLOCK) window.addEventListener(type, guard, true);
            const host = document.createElement('div');
            host.setAttribute('data-peapod-primary-only', '1');
            host.style.cssText = 'position:fixed;inset:0;z-index:2147483647;pointer-events:auto;';
            const shadow = host.attachShadow({ mode: 'closed' });
            shadow.innerHTML = '<style>div{position:fixed;inset:0;display:flex;align-items:center;justify-content:center;background:rgba(0,0,0,.08);cursor:not-allowed;font:600 12px system-ui,sans-serif}span{padding:6px 12px;border-radius:999px;background:rgba(20,20,20,.82);color:#fff;box-shadow:0 2px 10px rgba(0,0,0,.25)}</style><div><span>' + {{labelJson}} + '</span></div>';
            const attach = () => { if (document.documentElement && !host.isConnected) document.documentElement.appendChild(host); };
            if (document.documentElement) attach(); else document.addEventListener('DOMContentLoaded', attach, { once: true });
          } catch (_) {}
        })();
        """;
    }

    /// <summary>录制任务专用：观察 DOM 弹窗/浮动提示并在出现后上报。</summary>
    public static string DialogPreload(string pageId)
    {
        var pageIdJson = System.Text.Json.JsonSerializer.Serialize(pageId);
        return $$"""
        (() => {
          try {
            if (window.__peapodDialog) return;
            window.__peapodDialog = true;
            const PAGE_ID = {{pageIdJson}};
            const MAX_TEXT = 4000;
            const MAX_SEL = 512;
            const QUIET = 220;
            const MAX_DELAY = 900;
            const MIN_GAP = 800;
            const DIALOGS = 'dialog[open],[role="dialog"],[role="alertdialog"],[aria-modal="true"],[role="alert"],[role="status"]';
            const FLOAT_ROLES = new Set(['alert', 'status']);
            const states = new WeakMap();
            const tracked = new Set();
            let timer = 0;
            let firstAt = 0;
            let lastSend = 0;
            const visible = (el) => {
              try {
                const r = el.getBoundingClientRect();
                const s = getComputedStyle(el);
                return !!(r.width || r.height) && s.display !== 'none' && s.visibility !== 'hidden' && Number(s.opacity || 1) > 0;
              } catch { return false; }
            };
            const floating = (el) => {
              try {
                let n = el;
                for (let i = 0; n && n.nodeType === 1 && i < 6; i++, n = n.parentElement) {
                  const p = getComputedStyle(n).position;
                  if (p === 'fixed' || p === 'sticky') return true;
                }
              } catch {}
              return false;
            };
            const inModal = (el) => {
              try { return !!el.closest('dialog[open],[role="dialog"],[role="alertdialog"],[aria-modal="true"]'); } catch { return false; }
            };
            const isCandidate = (el) => {
              if (!el || el.nodeType !== 1) return false;
              const tag = String(el.localName || '').toLowerCase();
              const role = String(el.getAttribute('role') || '').toLowerCase();
              if (tag === 'dialog' && el.hasAttribute('open')) return true;
              if (role === 'dialog' || role === 'alertdialog' || el.getAttribute('aria-modal') === 'true') return true;
              if (FLOAT_ROLES.has(role)) return floating(el) && !inModal(el);
              return false;
            };
            const describe = (el) => {
              const tag = String(el.localName || el.tagName || '').toLowerCase();
              const role = String(el.getAttribute('role') || '').toLowerCase();
              let kind = 'modal';
              if (tag === 'dialog' || role === 'dialog' || role === 'alertdialog') kind = 'dialog';
              else if (FLOAT_ROLES.has(role)) kind = 'toast';
              const id = el.id ? '#' + el.id : '';
              const cls = typeof el.className === 'string' ? el.className.trim().split(/\s+/).filter(Boolean).slice(0, 3).join('.') : '';
              const selector = (id || (tag + (cls ? '.' + cls : ''))).slice(0, MAX_SEL);
              let text = '';
              try { text = (el.innerText || el.textContent || '').trim(); } catch {}
              return { kind, role, selector, text: text.slice(0, MAX_TEXT) };
            };
            const send = (kind, role, text, selector) => {
              const now = Date.now();
              if (now - lastSend < MIN_GAP) return;
              lastSend = now;
              try {
                if (window.awaui && typeof window.awaui.postMessage === 'function') {
                  window.awaui.postMessage(JSON.stringify({
                    type: 'dialog', pageId: PAGE_ID, kind, role, text, selector, value: ''
                  }));
                }
              } catch {}
            };
            const consider = (el) => {
              if (!visible(el)) return;
              const d = describe(el);
              const now = Date.now();
              const prev = states.get(el);
              if (prev && prev.text === d.text && now - prev.at < 5000) return;
              states.set(el, { text: d.text, at: now });
              if (!d.text && d.kind !== 'dialog') return;
              tracked.add(el);
              send(d.kind, d.role, d.text, d.selector);
            };
            const scan = () => {
              for (const el of tracked) {
                if (!el.isConnected || !isCandidate(el) || !visible(el)) {
                  tracked.delete(el);
                  states.delete(el);
                }
              }
              let nodes;
              try { nodes = document.querySelectorAll(DIALOGS); } catch { return; }
              for (const el of nodes) consider(el);
            };
            const schedule = () => {
              const now = Date.now();
              if (!firstAt) firstAt = now;
              clearTimeout(timer);
              const wait = Math.max(0, Math.min(QUIET, MAX_DELAY - (now - firstAt)));
              timer = setTimeout(() => { timer = 0; firstAt = 0; scan(); }, wait);
            };
            const start = () => {
              try {
                new MutationObserver(schedule).observe(document.documentElement || document, { childList: true, subtree: true, attributes: true, characterData: true });
              } catch {}
              schedule();
            };
            if (document.documentElement) start(); else document.addEventListener('DOMContentLoaded', start, { once: true });
          } catch {}
        })();
        """;
    }

    /// <summary>页面差异快照脚本：返回标题、URL、有界正文文本与 readyState。</summary>
    public static string PageDiffScript() => """
        (() => {
          let text = '';
          try { text = ((document.body && document.body.innerText) || '').slice(0, 4000); } catch {}
          return {
            title: (document.title || '').slice(0, 300),
            url: (location.href || '').slice(0, 1000),
            text,
            readyState: document.readyState || '',
          };
        })();
        """;

    /// <summary>验证探针：读取页面文本、URL、HTTP 状态、console 错误与选择器可见性。</summary>
    public static string VerificationScript(IReadOnlyList<VerificationCheck> checks)
    {
        var payload = System.Text.Json.JsonSerializer.Serialize(checks, Json.Compact);
        return $$"""
        (() => {
          const checks = {{payload}};
          const d = window.__peapodDiag || { console: [], errors: [] };
          let httpStatus = 0;
          try {
            const nav = performance.getEntriesByType('navigation')[0];
            if (nav && typeof nav.responseStatus === 'number') httpStatus = nav.responseStatus;
          } catch {}
          let text = '';
          try { text = ((document.body && document.body.innerText) || '').slice(0, 4000); } catch {}
          const rows = [];
          for (let i = 0; i < checks.length; i++) {
            const check = checks[i];
            const row = { index: i, exists: false, visible: false, text: '', error: '' };
            if (check.kind === 'text' || check.kind === 'dom') {
              try {
                const el = check.selector ? document.querySelector(check.selector) : document.body;
                row.exists = !!el;
                if (el) {
                  try { row.text = (el.innerText || el.textContent || '').slice(0, 4000); } catch {}
                  try {
                    const rect = el.getBoundingClientRect();
                    const style = getComputedStyle(el);
                    row.visible = !!(rect.width || rect.height) && style.display !== 'none' && style.visibility !== 'hidden';
                  } catch {}
                }
              } catch (err) { row.error = String(err && err.message || err).slice(0, 500); }
            }
            rows.push(row);
          }
          const consoleErrors = (d.console || []).filter(item => item.level === 'error').map(item => item.text)
            .concat((d.errors || []).map(item => item.message || 'error')).slice(-20);
          return {
            href: location.href,
            readyState: document.readyState,
            httpStatus,
            text,
            consoleErrors,
            diagnosticsAvailable: !!window.__peapodDiag,
            checks: rows,
          };
        })();
        """;
    }

    /// <summary>
    /// 轻量、按需的诊断收集器：有界环形缓冲保存 console、未捕获错误与网络活动，
    /// 通过 window.__peapodDiag 读取。自带幂等守卫，重复注入不会二次包裹。
    /// </summary>
    public static string DiagPreload() => """
        (() => {
          try {
            if (window.__peapodDiag) return;
            const MAX = 200;
            const diag = { console: [], network: [], errors: [] };
            window.__peapodDiag = diag;
            const now = () => Date.now();
            const push = (arr, item) => { arr.push(item); if (arr.length > MAX) arr.shift(); };
            const clip = (s) => String(s).slice(0, 2000);

            for (const level of ['log', 'info', 'warn', 'error', 'debug']) {
              const orig = typeof console[level] === 'function' ? console[level].bind(console) : null;
              if (!orig) continue;
              console[level] = (...args) => {
                try {
                  const text = args.map((a) => {
                    if (typeof a === 'string') return a;
                    if (a instanceof Error || (a && typeof a.message === 'string' && typeof a.stack === 'string')) {
                      return a.stack || String(a);
                    }
                    try { return JSON.stringify(a); } catch { return String(a); }
                  }).join(' ');
                  push(diag.console, { level, text: clip(text), ts: now() });
                } catch {}
                return orig(...args);
              };
            }

            window.addEventListener('error', (e) => {
              try { push(diag.errors, { message: clip(e.message || (e.error && e.error.message) || 'error'), source: e.filename || '', line: e.lineno || 0, ts: now() }); } catch {}
            });
            window.addEventListener('unhandledrejection', (e) => {
              try { const r = e.reason; push(diag.errors, { message: clip(r && r.message ? r.message : r), rejection: true, ts: now() }); } catch {}
            });

            if (typeof window.fetch === 'function') {
              const origFetch = window.fetch;
              const fetchMeta = (args) => {
                try {
                  const req = args[0];
                  const url = clip(typeof req === 'string' ? req : (req && (req.url || req.href)) || '');
                  const method = String((args[1] && args[1].method) || (req && req.method) || 'GET');
                  return { url, method };
                } catch { return { url: '', method: 'GET' }; }
              };
              window.fetch = function (...args) {
                const start = now();
                let p;
                try { p = origFetch.apply(this, args); }
                catch (err) { const m = fetchMeta(args); push(diag.network, { method: m.method, url: m.url, status: 0, error: clip(err), ts: start }); throw err; }
                const m = fetchMeta(args);
                return p.then((resp) => {
                  try { push(diag.network, { method: m.method, url: m.url, status: resp.status, ok: resp.ok, duration: now() - start, ts: start }); } catch {}
                  return resp;
                }, (err) => {
                  try { push(diag.network, { method: m.method, url: m.url, status: 0, error: clip(err), duration: now() - start, ts: start }); } catch {}
                  throw err;
                });
              };
            }

            if (typeof window.XMLHttpRequest === 'function') {
              const proto = window.XMLHttpRequest.prototype;
              const origOpen = proto.open;
              const origSend = proto.send;
              proto.open = function (method, url, ...rest) {
                const ret = origOpen.call(this, method, url, ...rest);
                try {
                  this.__peapod = {
                    method: typeof method === 'string' ? method : 'GET',
                    url: typeof url === 'string' ? clip(url) : '',
                    ts: now(),
                  };
                } catch {}
                return ret;
              };
              proto.send = function (...args) {
                const meta = this.__peapod;
                if (meta) {
                  this.addEventListener('loadend', () => {
                    try { push(diag.network, { method: meta.method, url: meta.url, status: this.status || 0, ok: this.status >= 200 && this.status < 400, duration: now() - meta.ts, ts: meta.ts }); } catch {}
                  }, { once: true });
                }
                return origSend.apply(this, args);
              };
            }

            try {
              if (typeof PerformanceObserver === 'function') {
                const seen = new Set();
                const po = new PerformanceObserver((list) => {
                  for (const e of list.getEntries()) {
                    try {
                      if (e.initiatorType === 'fetch' || e.initiatorType === 'xmlhttprequest') continue;
                      if (seen.has(e)) continue;
                      if (seen.size > 1000) seen.clear();
                      seen.add(e);
                      push(diag.network, { method: 'GET', url: clip(e.name), status: e.responseStatus || 0, resource: e.initiatorType || '', duration: Math.round(e.duration), ts: now() });
                    } catch {}
                  }
                });
                po.observe({ type: 'resource', buffered: true });
              }
            } catch {}
          } catch {}
        })();
        """;

    /// <summary>一次 Eval 读出收集器 + 页面自身状态；navigation 条目给出主文档 HTTP 状态码。</summary>
    public static string DiagScript() => """
        (() => {
            const d = window.__peapodDiag || { console: [], network: [], errors: [] };
            let httpStatus = 0;
            try {
              const nav = performance.getEntriesByType('navigation')[0];
              if (nav && typeof nav.responseStatus === 'number') httpStatus = nav.responseStatus;
            } catch {}
            let text = '';
            try { text = ((document.body && document.body.innerText) || '').slice(0, 4000); } catch {}
            return {
              href: location.href,
              title: document.title,
              readyState: document.readyState,
              httpStatus,
              text,
              console: d.console.slice(-100),
              network: d.network.slice(-100),
              errors: d.errors.slice(-50),
            };
          })();
        """;

    /// <summary>惰性路径：先安装收集器（幂等）再读取，外层 IIFE 只有一个完成值。</summary>
    public static string DiagOnDemand() =>
        "(() => {\n  " + DiagPreload() + "\n  return " + DiagScript() + "\n})();";
}
