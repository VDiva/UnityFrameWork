var WXAdSkipCardLibrary = {
    $wxAdSkipCardState: {
        callback: 0,
        card: null,
        bound: false,
        loading: false,
        emit: function (payload) {
            var cb = wxAdSkipCardState.callback;
            if (!cb) return;
            var json = '';
            try {
                json = JSON.stringify(payload || {});
            } catch (e) {
                json = '{"type":"error","errCode":-1,"errMsg":"json stringify failed"}';
            }
            var len = lengthBytesUTF8(json) + 1;
            var ptr = _malloc(len);
            stringToUTF8(json, ptr, len);
            try {
                if (typeof Module !== 'undefined' && typeof Module.dynCall_vi === 'function') {
                    Module.dynCall_vi(cb, ptr);
                } else if (typeof dynCall === 'function') {
                    dynCall('vi', cb, [ptr]);
                }
            } finally {
                _free(ptr);
            }
        },
        isSupported: function () {
            if (typeof wx === 'undefined' || typeof wx.createAdSkipCard !== 'function') {
                return false;
            }
            if (typeof wx.canIUse === 'function') {
                try {
                    return !!wx.canIUse('createAdSkipCard');
                } catch (e) {
                    return true;
                }
            }
            return true;
        },
        ensureCard: function () {
            if (!wxAdSkipCardState.isSupported()) {
                return null;
            }
            if (!wxAdSkipCardState.card) {
                wxAdSkipCardState.card = wx.createAdSkipCard();
            }
            var card = wxAdSkipCardState.card;
            if (card && !wxAdSkipCardState.bound) {
                wxAdSkipCardState.bound = true;
                if (typeof card.onLoad === 'function') {
                    card.onLoad(function (res) {
                        wxAdSkipCardState.loading = false;
                        wxAdSkipCardState.emit({
                            type: 'load',
                            ok: true,
                            raw: res ? JSON.stringify(res) : ''
                        });
                    });
                }
                if (typeof card.onShow === 'function') {
                    card.onShow(function (res) {
                        wxAdSkipCardState.emit({
                            type: 'show',
                            ok: true,
                            raw: res ? JSON.stringify(res) : ''
                        });
                    });
                }
                if (typeof card.onClose === 'function') {
                    card.onClose(function (res) {
                        var result = '';
                        if (typeof res === 'string') {
                            result = res;
                        } else if (res && typeof res.result === 'string') {
                            result = res.result;
                        }
                        wxAdSkipCardState.emit({
                            type: 'close',
                            ok: true,
                            result: result,
                            raw: res ? JSON.stringify(res) : ''
                        });
                    });
                }
                if (typeof card.onError === 'function') {
                    card.onError(function (err) {
                        wxAdSkipCardState.loading = false;
                        wxAdSkipCardState.emit({
                            type: 'error',
                            ok: false,
                            errCode: err && typeof err.errCode === 'number' ? err.errCode : -1,
                            errMsg: err && err.errMsg ? String(err.errMsg) : (err ? String(err) : 'unknown error'),
                            raw: err ? JSON.stringify(err) : ''
                        });
                    });
                }
                if (typeof card.onUse === 'function') {
                    card.onUse(function (res) {
                        wxAdSkipCardState.emit({
                            type: 'use',
                            ok: true,
                            raw: res ? JSON.stringify(res) : ''
                        });
                    });
                }
            }
            return card;
        }
    },

    WX_AdSkipCard_SetCallback: function (callbackPtr) {
        wxAdSkipCardState.callback = callbackPtr;
    },

    WX_AdSkipCard_IsSupported: function () {
        return wxAdSkipCardState.isSupported() ? 1 : 0;
    },

    WX_AdSkipCard_Load: function () {
        var card = wxAdSkipCardState.ensureCard();
        if (!card || typeof card.load !== 'function') {
            wxAdSkipCardState.emit({
                type: 'load',
                ok: false,
                errCode: -9001,
                errMsg: 'createAdSkipCard not supported in current runtime'
            });
            return;
        }
        try {
            wxAdSkipCardState.loading = true;
            var ret = card.load();
            if (ret && typeof ret.then === 'function') {
                ret.then(function (res) {
                    if (wxAdSkipCardState.loading) {
                        wxAdSkipCardState.loading = false;
                        wxAdSkipCardState.emit({
                            type: 'load',
                            ok: true,
                            raw: res ? JSON.stringify(res) : ''
                        });
                    }
                }).catch(function (err) {
                    if (wxAdSkipCardState.loading) {
                        wxAdSkipCardState.loading = false;
                        wxAdSkipCardState.emit({
                            type: 'load',
                            ok: false,
                            errCode: err && typeof err.errCode === 'number' ? err.errCode : -1,
                            errMsg: err && err.errMsg ? String(err.errMsg) : (err ? String(err) : 'load rejected'),
                            raw: err ? JSON.stringify(err) : ''
                        });
                    }
                });
            }
        } catch (e) {
            wxAdSkipCardState.loading = false;
            wxAdSkipCardState.emit({
                type: 'load',
                ok: false,
                errCode: -9002,
                errMsg: e && e.message ? String(e.message) : String(e)
            });
        }
    },

    WX_AdSkipCard_Show: function () {
        var card = wxAdSkipCardState.ensureCard();
        if (!card || typeof card.show !== 'function') {
            wxAdSkipCardState.emit({
                type: 'error',
                ok: false,
                errCode: -9001,
                errMsg: 'createAdSkipCard.show not supported in current runtime'
            });
            return;
        }
        try {
            var ret = card.show();
            if (ret && typeof ret.catch === 'function') {
                ret.catch(function (err) {
                    wxAdSkipCardState.emit({
                        type: 'error',
                        ok: false,
                        errCode: err && typeof err.errCode === 'number' ? err.errCode : -1002,
                        errMsg: err && err.errMsg ? String(err.errMsg) : (err ? String(err) : 'show rejected'),
                        raw: err ? JSON.stringify(err) : ''
                    });
                });
            }
        } catch (e) {
            wxAdSkipCardState.emit({
                type: 'error',
                ok: false,
                errCode: -9003,
                errMsg: e && e.message ? String(e.message) : String(e)
            });
        }
    },

    WX_AdSkipCard_GetBenefitInfo: function () {
        var card = wxAdSkipCardState.ensureCard();
        if (!card || typeof card.getBenefitInfo !== 'function') {
            wxAdSkipCardState.emit({
                type: 'benefit',
                ok: false,
                hasEquity: false,
                endDate: '',
                errCode: -9004,
                errMsg: 'getBenefitInfo not supported (requires base lib >= 3.18.3)'
            });
            return;
        }
        var emitBenefit = function (res) {
            wxAdSkipCardState.emit({
                type: 'benefit',
                ok: true,
                hasEquity: !!(res && res.hasEquity),
                endDate: res && res.endDate ? String(res.endDate) : '',
                raw: res ? JSON.stringify(res) : ''
            });
        };
        try {
            var ret = card.getBenefitInfo();
            if (ret && typeof ret.then === 'function') {
                ret.then(emitBenefit).catch(function (err) {
                    wxAdSkipCardState.emit({
                        type: 'benefit',
                        ok: false,
                        hasEquity: false,
                        endDate: '',
                        errCode: err && typeof err.errCode === 'number' ? err.errCode : -1007,
                        errMsg: err && err.errMsg ? String(err.errMsg) : (err ? String(err) : 'getBenefitInfo rejected'),
                        raw: err ? JSON.stringify(err) : ''
                    });
                });
            } else {
                emitBenefit(ret);
            }
        } catch (e) {
            wxAdSkipCardState.emit({
                type: 'benefit',
                ok: false,
                hasEquity: false,
                endDate: '',
                errCode: -9005,
                errMsg: e && e.message ? String(e.message) : String(e)
            });
        }
    }
};

autoAddDeps(WXAdSkipCardLibrary, '$wxAdSkipCardState');
mergeInto(LibraryManager.library, WXAdSkipCardLibrary);
