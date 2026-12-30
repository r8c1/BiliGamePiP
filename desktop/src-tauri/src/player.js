// WebView2 播放器适配层。只在主文档内运行，不向桌面进程发送消息。
(() => {
    if (window !== window.top) return;
    const containers = '#bilibili-player, .bpx-player-container, #live-player-ctnr, .live-player-mounter';
    let observer, timer, waiting, waitMessage, fallback;
    let messageId = 0;

    function getPlayer() {
        try {
            if (window.player && typeof window.player.play === 'function' && typeof window.player.pause === 'function') {
                return window.player;
            }
        } catch (_) {}
        return null;
    }

    function findMedia() {
        const candidates = [];
        const collect = (root) => {
            if (!root || !root.querySelectorAll) return;
            root.querySelectorAll('video, bwp-video').forEach(el => candidates.push(el));
            root.querySelectorAll('*').forEach(el => {
                if (el.shadowRoot) collect(el.shadowRoot);
            });
        };
        collect(document);
        document.querySelectorAll('iframe').forEach(frame => {
            try {
                if (frame.contentDocument) collect(frame.contentDocument);
            } catch (_) {}
        });
        if (candidates.length === 0) return null;
        // Don't turn a failed player command into a click on an unrelated preview.
        const primary = candidates.filter(el => {
            while (el) {
                if (el.closest(containers + ', .bpx-player-video-wrap')) return true;
                el = el.getRootNode().host || el.ownerDocument.defaultView?.frameElement;
            }
            return false;
        });
        if (!primary.length && (candidates.length !== 1 || document.querySelector(containers))) return null;

        return (primary.length ? primary : candidates).sort((a, b) => {
            const aReady = (a.readyState || 0) > 0 || (a.duration || 0) > 0 ? 1 : 0;
            const bReady = (b.readyState || 0) > 0 || (b.duration || 0) > 0 ? 1 : 0;
            if (aReady !== bReady) return bReady - aReady;

            const ra = a.getBoundingClientRect ? a.getBoundingClientRect() : { width: 0, height: 0 };
            const rb = b.getBoundingClientRect ? b.getBoundingClientRect() : { width: 0, height: 0 };
            return (rb.width * rb.height) - (ra.width * ra.height);
        })[0];
    }

    function formatTime(sec) {
        if (!isFinite(sec) || sec < 0) return '00:00';
        sec = Math.floor(sec);
        const h = Math.floor(sec / 3600);
        const m = Math.floor((sec % 3600) / 60);
        const s = sec % 60;
        const pad = n => String(n).padStart(2, '0');
        return h > 0 ? `${h}:${pad(m)}:${pad(s)}` : `${pad(m)}:${pad(s)}`;
    }

    function osd(text, duration = 1150) {
        messageId++;
        let el = document.getElementById('biligamepip-osd');
        if (!el) {
            el = document.createElement('div');
            el.id = 'biligamepip-osd';
            el.lang = 'zh-Hans';
            el.setAttribute('role', 'status');
            Object.assign(el.style, {
                position: 'fixed',
                top: '12px',
                left: '50%',
                transform: 'translateX(-50%)',
                zIndex: '2147483647',
                pointerEvents: 'none',
                padding: '8px 12px',
                borderRadius: '8px',
                background: 'rgba(20, 20, 22, 0.94)',
                color: '#ffffff',
                fontSize: '13px',
                fontWeight: '500',
                fontFamily: '"Microsoft YaHei UI", "Segoe UI", sans-serif',
                letterSpacing: '0',
                boxShadow: '0 4px 16px rgba(0, 0, 0, 0.45)',
                border: '1px solid rgba(255, 255, 255, 0.1)',
                boxSizing: 'border-box',
                width: 'max-content',
                maxWidth: 'calc(100vw - 24px)',
                textAlign: 'center',
                overflowWrap: 'anywhere',
                lineBreak: 'strict',
                lineHeight: '1.5',
                fontVariantNumeric: 'tabular-nums',
                transition: 'opacity 160ms cubic-bezier(0.22, 1, 0.36, 1)'
            });
            document.documentElement.appendChild(el);
        }
        el.textContent = text;
        el.style.opacity = '1';
        clearTimeout(timer);
        timer = setTimeout(() => {
            if (el) el.style.opacity = '0';
        }, duration);
    }

    // Some player versions return a promise, others change state on a later tick.
    // Only the newest command can replace the current message.
    async function confirm(id, result, matches, success, failure) {
        let timeout;
        try {
            if (result?.then) {
                const limit = new Promise((_, reject) => { timeout = setTimeout(reject, 2500); });
                result = await Promise.race([result, limit]);
            }
            for (let i = 0; i < 16 && id === messageId; i++) {
                if (matches()) return osd(success);
                if (result === false) break;
                await new Promise(resolve => setTimeout(resolve, 60));
            }
        } catch (_) {
            // Both a rejected request and a stale player can fail confirmation.
        } finally {
            clearTimeout(timeout);
        }
        if (id === messageId) osd(failure);
    }

    function toggle() {
        const id = ++messageId;
        const bp = getPlayer();
        let play;
        try {
            play = bp?.isPaused?.();
            if (typeof play === 'boolean') {
                const result = play ? bp.play() : bp.pause();
                return confirm(id, result, () => bp.isPaused() === !play,
                    play ? '继续播放' : '已暂停', play ? '播放失败，请先点击视频' : '暂停失败，请重试');
            }
        } catch (_) {
            // Retain the original intent if a method changed state before throwing.
        }

        try {
            const v = findMedia();
            if (v) {
                if (typeof play !== 'boolean') play = v.paused;
                const result = v.paused === play ? (play ? v.play() : v.pause()) : undefined;
                return confirm(id, result, () => v.paused === !play,
                    play ? '继续播放' : '已暂停', play ? '播放失败，请先点击视频' : '暂停失败，请重试');
            }
            const button = document.querySelector('.bpx-player-ctrl-play');
            if (!bp && button) {
                button.click();
                return osd('已发送播放切换请求');
            }
        } catch (_) {
            return osd('播放控制失败，请先点击视频');
        }
        osd(bp ? '播放器暂不可用，请重试' : '未检测到正在播放的视频');
    }

    function seekTarget(current, duration, delta) {
        const target = Math.max(0, current + delta);
        return Number.isFinite(duration) && duration > 0
            ? Math.min(target, Math.max(0, duration - 0.1)) : target;
    }

    function seek(delta) {
        if (location.hostname === 'live.bilibili.com') return osd('直播暂不支持快进或快退');
        const id = ++messageId;
        const bp = getPlayer();
        const failure = '跳转失败，请稍后重试';
        let target;
        const report = (result, read) => confirm(id, result, () => Math.abs(read() - target) < 0.8,
            `${delta > 0 ? '+' : ''}${delta} 秒 · ${formatTime(target)}`, failure);
        try {
            if (typeof bp?.seek === 'function') {
                const current = Number(bp.getCurrentTime());
                if (Number.isFinite(current)) {
                    target = seekTarget(current, Number(bp.getDuration?.()), delta);
                    return report(bp.seek(target), () => bp.getCurrentTime());
                }
            }
        } catch (_) {
            // Reuse the absolute target so a partially applied seek isn't repeated.
        }
        try {
            const v = findMedia();
            if (!v) return osd(bp ? failure : '未检测到正在播放的视频');
            target = target === undefined
                ? seekTarget(Number(v.currentTime), Number(v.duration), delta)
                : seekTarget(target, Number(v.duration), 0);
            if (v.currentTime !== target) v.currentTime = target;
            return report(undefined, () => v.currentTime);
        } catch (_) {
            osd(failure);
        }
    }

    function restore() {
        messageId++;
        clearTimeout(waiting);
        waiting = undefined;
        fallback?.classList.remove('biligamepip-mini-media');
        fallback = null;
        document.getElementById('biligamepip-osd')?.remove();
        if (observer) {
            observer.disconnect();
            observer = null;
        }
        document.documentElement.classList.remove('biligamepip-mini-active');
        const st = document.getElementById('biligamepip-mini-style');
        if (st) st.remove();
        window.dispatchEvent(new Event('resize'));
    }

    function mini() {
        const styleId = 'biligamepip-mini-style';
        let style = document.getElementById(styleId);
        if (!style) {
            style = document.createElement('style');
            style.id = styleId;
            style.textContent = `
                html.biligamepip-mini-active,
                html.biligamepip-mini-active body {
                    overflow: hidden !important;
                    background: #000 !important;
                    margin: 0 !important;
                    padding: 0 !important;
                }
                html.biligamepip-mini-active #bilibili-player,
                html.biligamepip-mini-active .bpx-player-container,
                html.biligamepip-mini-active #live-player-ctnr,
                html.biligamepip-mini-active .live-player-mounter,
                html.biligamepip-mini-active .biligamepip-mini-media {
                    position: fixed !important;
                    top: 0 !important;
                    left: 0 !important;
                    right: 0 !important;
                    bottom: 0 !important;
                    width: 100vw !important;
                    height: 100vh !important;
                    max-width: none !important;
                    max-height: none !important;
                    min-width: 0 !important;
                    min-height: 0 !important;
                    margin: 0 !important;
                    padding: 0 !important;
                    z-index: 2147483640 !important;
                    background: #000 !important;
                }
                html.biligamepip-mini-active .biligamepip-mini-media {
                    object-fit: contain !important;
                }
                html.biligamepip-mini-active .bpx-player-primary-area,
                html.biligamepip-mini-active .bpx-player-video-area,
                html.biligamepip-mini-active .bpx-player-video-perch,
                html.biligamepip-mini-active .bpx-player-video-wrap {
                    width: 100% !important;
                    height: 100% !important;
                }
                html.biligamepip-mini-active .bpx-player-sending-area,
                html.biligamepip-mini-active .bpx-player-auxiliary,
                html.biligamepip-mini-active .bili-header,
                html.biligamepip-mini-active #biliMainHeader {
                    display: none !important;
                }
            `;
            (document.head || document.documentElement).appendChild(style);
        }

        const syncClass = () => {
            const container = document.querySelector(containers);
            const media = container ? null : document.querySelectorAll('video, bwp-video');
            const next = media?.length === 1 ? media[0] : null;
            const changed = fallback !== next;
            if (changed) {
                fallback?.classList.remove('biligamepip-mini-media');
                fallback = next;
                fallback?.classList.add('biligamepip-mini-media');
            }
            const active = !!(container || fallback);
            const classes = document.documentElement.classList;
            if (changed || classes.contains('biligamepip-mini-active') !== active) {
                classes.toggle('biligamepip-mini-active', active);
                window.dispatchEvent(new Event('resize'));
            }
            if (active && waiting !== undefined) {
                clearTimeout(waiting);
                waiting = undefined;
                if (waitMessage === messageId) document.getElementById('biligamepip-osd')?.remove();
            } else if (!active && waiting === undefined) {
                osd('正在等待播放器…', 3000);
                waitMessage = messageId;
                waiting = setTimeout(() => {
                    osd('未识别到播放器，请左键点托盘返回选片', 4000);
                    waitMessage = messageId;
                }, 3500);
            }
            return active;
        };

        const active = syncClass();
        if (!observer) {
            let pending = false;
            observer = new MutationObserver(() => {
                if (pending) return;
                pending = true;
                requestAnimationFrame(() => {
                    pending = false;
                    if (observer) syncClass();
                });
            });
            observer.observe(document.documentElement, { childList: true, subtree: true });
        }
        setTimeout(() => { if (observer) window.dispatchEvent(new Event('resize')); }, 120);
        return active;
    }

    window.__bgp = { toggle, seek, mini, restore, osd };
})();
