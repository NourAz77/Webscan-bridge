/*! webscan.js | WebScan Bridge browser client | MIT License */
(function (root) {
  'use strict';

  const DEFAULT_HOST = '127.0.0.1';
  const DEFAULT_PORT = 17890;

  class WebScanError extends Error {
    constructor(code, message) {
      super(message);
      this.name = 'WebScanError';
      this.code = code;
    }
  }

  class WebScan {
    constructor(options = {}) {
      this.host = options.host || DEFAULT_HOST;
      this.port = options.port || DEFAULT_PORT;
      this.connectTimeout = options.connectTimeout || 4000;
      this.version = null;
      this.onclose = null;
      this._socket = null;
      this._connecting = null;
      this._pending = new Map();
      this._nextId = 1;
    }

    get connected() {
      return !!this._socket && this._socket.readyState === WebSocket.OPEN;
    }

    async isRunning() {
      const controller = new AbortController();
      const timer = setTimeout(() => controller.abort(), 1500);
      try {
        const response = await fetch(`http://${this.host}:${this.port}/api/health`, { signal: controller.signal });
        return response.ok;
      } catch {
        return false;
      } finally {
        clearTimeout(timer);
      }
    }

    connect() {
      if (this.connected) return Promise.resolve(this);
      if (this._connecting) return this._connecting;

      this._connecting = new Promise((resolve, reject) => {
        const socket = new WebSocket(`ws://${this.host}:${this.port}/ws`);
        let settled = false;

        const fail = (message) => {
          if (settled) return;
          settled = true;
          clearTimeout(timer);
          this._connecting = null;
          reject(new WebScanError('unreachable', message));
        };

        const timer = setTimeout(() => {
          socket.close();
          fail('WebScan Bridge did not answer. Is it running?');
        }, this.connectTimeout);

        socket.onmessage = (event) => {
          const message = JSON.parse(event.data);
          if (message.type !== 'hello' || settled) return;

          settled = true;
          clearTimeout(timer);
          this._socket = socket;
          this._connecting = null;
          this.version = message.version;
          socket.onmessage = (e) => this._dispatch(JSON.parse(e.data));
          resolve(this);
        };

        socket.onerror = () => fail('Could not connect to WebScan Bridge. Is it running?');
        socket.onclose = () => {
          if (this._socket === socket) this._dropped();
          else fail('WebScan Bridge closed the connection. Is this site in Bridge:AllowedOrigins?');
        };
      });

      return this._connecting;
    }

    close() {
      if (this._socket) this._socket.close();
    }

    async listScanners() {
      const reply = await this._request({ type: 'listScanners' });
      return reply.scanners;
    }

    async scan(scannerId, options = {}, { onPage } = {}) {
      const pages = [];
      const reply = await this._request({ type: 'scan', scannerId, options }, (message) => {
        const page = toPage(message.page);
        pages.push(page);
        if (onPage) onPage(page);
      });

      return {
        pages,
        pdf: reply.pdf ? base64ToBlob(reply.pdf, 'application/pdf') : null,
        saved: !!reply.saved,
      };
    }

    cancel() {
      if (this.connected) this._socket.send(JSON.stringify({ type: 'cancel' }));
    }

    async _request(message, onPage) {
      await this.connect();
      const id = String(this._nextId++);

      return new Promise((resolve, reject) => {
        this._pending.set(id, { resolve, reject, onPage });
        this._socket.send(JSON.stringify({ ...message, id }));
      });
    }

    _dispatch(message) {
      const pending = this._pending.get(message.id);
      if (!pending) return;

      if (message.type === 'page') {
        if (pending.onPage) pending.onPage(message);
        return;
      }

      this._pending.delete(message.id);
      if (message.type === 'error') pending.reject(new WebScanError(message.code, message.message));
      else pending.resolve(message);
    }

    _dropped() {
      this._socket = null;
      const error = new WebScanError('disconnected', 'Lost the connection to WebScan Bridge.');
      for (const pending of this._pending.values()) pending.reject(error);
      this._pending.clear();
      if (typeof this.onclose === 'function') this.onclose();
    }
  }

  function toPage(raw) {
    const blob = base64ToBlob(raw.data, raw.mimeType);
    return {
      index: raw.index,
      width: raw.width,
      height: raw.height,
      dpi: raw.dpi,
      mimeType: raw.mimeType,
      blob,
      url: URL.createObjectURL(blob),
    };
  }

  function base64ToBlob(base64, type) {
    const binary = atob(base64);
    const bytes = new Uint8Array(binary.length);
    for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
    return new Blob([bytes], { type });
  }

  WebScan.Error = WebScanError;

  if (typeof module === 'object' && module.exports) module.exports = WebScan;
  else root.WebScan = WebScan;
})(typeof self !== 'undefined' ? self : this);
