import json
import unittest
from typing import Any, ClassVar

from starlette.testclient import TestClient

from server import CHOICES, UI_MIME, UI_URI, mcp


class MCPAppTests(unittest.TestCase):
    client: ClassVar[TestClient]

    @classmethod
    def setUpClass(cls) -> None:
        cls.client = TestClient(mcp.streamable_http_app(), base_url="http://127.0.0.1:8000")
        cls.client.__enter__()
        cls.addClassCleanup(cls.client.__exit__, None, None, None)

    def setUp(self) -> None:
        self.request_id = 0
        self.headers = {"Accept": "application/json, text/event-stream"}
        initialized = self.rpc("initialize", {
            "protocolVersion": "2025-11-25",
            "capabilities": {},
            "clientInfo": {"name": "favorites-tests", "version": "1.0.0"},
        })
        self.headers["MCP-Protocol-Version"] = initialized["protocolVersion"]
        response = self.client.post("/mcp", headers=self.headers, json={
            "jsonrpc": "2.0", "method": "notifications/initialized",
        })
        self.assertEqual(response.status_code, 202)

    def rpc(self, method: str, params: dict[str, Any]) -> dict[str, Any]:
        self.request_id += 1
        response = self.client.post("/mcp", headers=self.headers, json={
            "jsonrpc": "2.0", "id": self.request_id, "method": method, "params": params,
        })
        self.assertEqual(response.status_code, 200, response.text)
        if response.headers.get("content-type", "").startswith("text/event-stream"):
            replies = [
                json.loads(line[5:].lstrip())
                for line in response.text.splitlines()
                if line.startswith("data:")
            ]
            matching = [reply for reply in replies if reply.get("id") == self.request_id]
            self.assertEqual(len(matching), 1, response.text)
            payload = matching[0]
        else:
            payload = response.json()
        self.assertNotIn("error", payload)
        return payload["result"]

    def test_tool_metadata_links_to_self_contained_html_resource(self) -> None:
        tools = {tool["name"]: tool for tool in self.rpc("tools/list", {})["tools"]}
        self.assertEqual(tools["show_favorites"]["_meta"]["ui"]["resourceUri"], UI_URI)
        self.assertEqual(tools["save_favorite"]["_meta"]["ui"]["visibility"], ["app"])
        self.assertNotIn("resourceUri", tools["save_favorite"]["_meta"]["ui"])
        resource = self.rpc("resources/read", {"uri": UI_URI})["contents"][0]
        self.assertEqual(resource["uri"], UI_URI)
        self.assertEqual(resource["mimeType"], UI_MIME)
        self.assertTrue(resource["text"].startswith("<!DOCTYPE html>"))
        self.assertIn('id="favorites"', resource["text"])
        self.assertEqual(resource["_meta"]["ui"]["csp"], {
            "connectDomains": [], "resourceDomains": [],
        })

    def test_show_form_returns_defaults_and_all_options(self) -> None:
        result = self.rpc("tools/call", {"name": "show_favorites", "arguments": {}})
        self.assertFalse(result.get("isError"))
        self.assertEqual(result["structuredContent"], {
            "categories": CHOICES, "category": "Food", "favorite": "Sushi",
        })
        self.assertTrue(result["content"])

    def test_every_valid_choice_is_validated_without_persistence(self) -> None:
        for category, values in CHOICES.items():
            for favorite in values:
                with self.subTest(category=category, favorite=favorite):
                    result = self.rpc("tools/call", {
                        "name": "save_favorite",
                        "arguments": {"category": category, "favorite": favorite},
                    })
                    self.assertFalse(result.get("isError"))
                    self.assertEqual(result["structuredContent"], {
                        "category": category,
                        "favorite": favorite,
                        "message": f"My favorite {category.lower()} is {favorite}.",
                    })
        form = self.rpc("tools/call", {"name": "show_favorites", "arguments": {}})
        self.assertEqual(form["structuredContent"]["favorite"], "Sushi")

    def test_invalid_submissions_return_explicit_tool_errors(self) -> None:
        for arguments in (
            {"category": "Food", "favorite": "Coffee"},
            {"category": "Unknown", "favorite": "Sushi"},
            {"category": "Food", "favorite": ""},
            {"category": "Food"},
            {"category": "Food", "favorite": "<script>alert(1)</script>"},
        ):
            with self.subTest(arguments=arguments):
                result = self.rpc("tools/call", {
                    "name": "save_favorite", "arguments": arguments,
                })
                self.assertTrue(result["isError"])
                self.assertTrue(result["content"][0]["text"])
                self.assertNotIn("structuredContent", result)

    def test_mcp_rejects_untrusted_host_and_origin(self) -> None:
        for headers in ({"Host": "untrusted.example"}, {"Origin": "https://untrusted.example"}):
            with self.subTest(headers=headers):
                response = self.client.post("/mcp", headers={**self.headers, **headers}, json={
                    "jsonrpc": "2.0", "id": 99, "method": "tools/list", "params": {},
                })
                self.assertIn(response.status_code, (403, 421))

    def test_local_preview_and_health_routes(self) -> None:
        self.assertEqual(self.client.get("/health").json(), {"status": "ok"})
        response = self.client.get("/preview")
        self.assertEqual(response.status_code, 200)
        self.assertIn("preview-only", response.text)
        self.assertIn('sandbox="allow-scripts"', response.text)


if __name__ == "__main__":
    unittest.main()
