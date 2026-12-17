import base64
import json
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path


analysis = json.loads(Path("docs/examples/analysis-response.json").read_text(encoding="utf-8"))
del analysis["document"]["fileName"]
del analysis["document"]["pages"]


ordered_text = (
    "[Page 1]\nPierwsza strona: Zażółć gęślą jaźń.\nKwota 125,50 zł.\n\n"
    "[Page 2]\n\n\n[Page 3]\nTrzecia strona: Łódź i źródło.\n\n"
)
ocr_text = "Syntetyczny skan. Zażółć gęślą jaźń. 125,50 zł."
mixed_text = (
    f"[Page 1]\nOriginal text on page one stays.\n\n[Page 2]\n{ocr_text}\n\n"
    "[Page 3]\n\n\n[Page 4]\nOriginal text on page four stays.\n\n"
)


class AnalysisStub(BaseHTTPRequestHandler):
    def do_GET(self):
        self.send_response(204)
        self.end_headers()

    def do_POST(self):
        request = json.loads(self.read_body())
        if self.path == "/api/chat":
            message, = request["messages"]
            image, = message["images"]
            if (
                request["model"] != "glm-ocr:q8_0"
                or request["stream"] is not False
                or message["content"] != "Text Recognition:"
                or not base64.b64decode(image, validate=True).startswith(b"\x89PNG\r\n\x1a\n")
            ):
                self.send_error(400)
                return

            self.write_json({
                "done": True,
                "done_reason": "stop",
                "message": {"role": "assistant", "content": ocr_text},
            })
            return

        text = request["messages"][1]["content"].replace("\r\n", "\n")
        if (
            self.path != "/api/v1/chat/completions"
            or request["model"] != "openrouter/free"
            or request["response_format"]["type"] != "json_object"
            or text not in (ordered_text, mixed_text)
        ):
            self.send_error(400)
            return

        self.write_json({
            "choices": [{"finish_reason": "stop", "message": {"content": json.dumps(analysis)}}]
        })

    def write_json(self, value):
        payload = json.dumps(value).encode("utf-8")
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(payload)))
        self.end_headers()
        self.wfile.write(payload)

    def read_body(self):
        if self.headers.get("Transfer-Encoding") != "chunked":
            return self.rfile.read(int(self.headers["Content-Length"]))
        payload = bytearray()
        while size := int(self.rfile.readline(), 16):
            payload.extend(self.rfile.read(size))
            self.rfile.read(2)
        self.rfile.readline()
        return payload


HTTPServer(("127.0.0.1", 5081), AnalysisStub).serve_forever()
