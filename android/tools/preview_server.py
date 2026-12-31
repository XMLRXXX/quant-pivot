#!/usr/bin/env python3
"""本地预览服务器：模拟 Android WebView 的静态资源和 /__proxy 网络代理，仅用于开发自测。"""
import base64
import json
import os
import sys
import urllib.parse
import urllib.request
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..'))
WWW = os.path.join(ROOT, 'app', 'src', 'main', 'assets', 'www')
SEED = os.path.join(ROOT, 'app', 'src', 'main', 'assets', 'seed')


def decode_charset(data, charset):
    cs = (charset or 'utf-8').strip().lower()
    if cs in ('gbk', 'gb2312', 'gb18030', 'gb-2312'):
        for enc in ('gb18030', 'gbk', 'gb2312'):
            try:
                return data.decode(enc)
            except UnicodeDecodeError:
                pass
        return data.decode('utf-8', errors='replace')
    try:
        return data.decode('utf-8')
    except UnicodeDecodeError:
        return data.decode('gb18030', errors='replace')


class Handler(SimpleHTTPRequestHandler):
    def log_message(self, fmt, *args):
        pass

    def _serve_file(self, path):
        try:
            with open(path, 'rb') as f:
                data = f.read()
        except OSError:
            self.send_error(404)
            return
        ctype = 'application/octet-stream'
        if path.endswith('.html'):
            ctype = 'text/html; charset=utf-8'
        elif path.endswith('.css'):
            ctype = 'text/css; charset=utf-8'
        elif path.endswith('.js'):
            ctype = 'application/javascript; charset=utf-8'
        elif path.endswith('.json'):
            ctype = 'application/json; charset=utf-8'
        elif path.endswith('.png'):
            ctype = 'image/png'
        self.send_response(200)
        self.send_header('Content-Type', ctype)
        self.send_header('Content-Length', str(len(data)))
        self.send_header('Cache-Control', 'no-store')
        self.end_headers()
        self.wfile.write(data)

    def do_GET(self):
        parsed = urllib.parse.urlparse(self.path)
        if parsed.path == '/__proxy':
            qs = urllib.parse.parse_qs(parsed.query)
            target = (qs.get('url') or [''])[0]
            charset = (qs.get('charset') or ['UTF-8'])[0]
            if not target.startswith('https://'):
                self.send_error(400, 'only https')
                return
            headers = {}
            raw_h = self.headers.get('X-QP-Headers')
            if raw_h:
                try:
                    headers = json.loads(base64.b64decode(raw_h).decode('utf-8'))
                except Exception:
                    headers = {}
            headers.setdefault('User-Agent', 'Mozilla/5.0 (Linux; Android 13; M2012K11AC) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Mobile Safari/537.36')
            headers['Accept-Encoding'] = 'identity'
            req = urllib.request.Request(target, headers=headers)
            try:
                with urllib.request.urlopen(req, timeout=16) as resp:
                    data = resp.read(4 * 1024 * 1024 + 1)
                    status = resp.status
                if len(data) > 4 * 1024 * 1024:
                    self.send_error(413, 'too large')
                    return
                text = decode_charset(data, charset)
                out = text.encode('utf-8')
                self.send_response(200)
                self.send_header('Content-Type', 'text/plain; charset=utf-8')
                self.send_header('Content-Length', str(len(out)))
                self.end_headers()
                self.wfile.write(out)
            except Exception as e:
                out = ('proxy error: ' + str(e)).encode('utf-8')
                self.send_response(502)
                self.send_header('Content-Type', 'text/plain; charset=utf-8')
                self.send_header('Content-Length', str(len(out)))
                self.end_headers()
                self.wfile.write(out)
            return
        if parsed.path == '/':
            self._serve_file(os.path.join(WWW, 'index.html'))
            return
        if parsed.path.startswith('/seed/'):
            name = os.path.basename(parsed.path)
            self._serve_file(os.path.join(SEED, name))
            return
        name = os.path.normpath(parsed.path.lstrip('/'))
        if '..' in name:
            self.send_error(403)
            return
        self._serve_file(os.path.join(WWW, name))


if __name__ == '__main__':
    port = int(sys.argv[1]) if len(sys.argv) > 1 else 8765
    srv = ThreadingHTTPServer(('127.0.0.1', port), Handler)
    print('preview server on http://127.0.0.1:%d' % port, flush=True)
    srv.serve_forever()
