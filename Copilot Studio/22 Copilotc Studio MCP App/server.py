"""Favorites form exposed as a Copilot Studio MCP App."""

from pathlib import Path
from typing import Literal

from mcp.server.fastmcp import FastMCP
from mcp.server.transport_security import TransportSecuritySettings
from mcp.types import ToolAnnotations
from pydantic import BaseModel, Field
from pydantic_settings import BaseSettings, SettingsConfigDict
from starlette.requests import Request
from starlette.responses import HTMLResponse, JSONResponse


class Settings(BaseSettings):
    model_config = SettingsConfigDict(env_prefix="MCP_", env_file=".env", extra="ignore")

    host: str = "127.0.0.1"
    port: int = Field(default=8000, ge=1, le=65535)
    allowed_hosts: list[str] = ["127.0.0.1:*", "localhost:*", "[::1]:*"]
    allowed_origins: list[str] = [
        "http://127.0.0.1:*", "http://localhost:*", "http://[::1]:*"
    ]


Category = Literal["Food", "Drink", "Hobby"]
CHOICES: dict[str, list[str]] = {
    "Food": ["Sushi", "Pizza", "Pasta"],
    "Drink": ["Coffee", "Tea", "Water"],
    "Hobby": ["Reading", "Gaming", "Travel"],
}
UI_URI = "ui://favorites/form.html"
UI_MIME = "text/html;profile=mcp-app"
WEB = Path(__file__).parent / "web"
settings = Settings()
mcp = FastMCP(
    "My Favorites",
    instructions=(
        "When the user wants to choose or share favorites, call show_favorites "
        "to render the interactive form. Do not invent a selection or claim it "
        "was saved before the user submits it. A submitted choice is shared "
        "only in the current conversation, not stored in a database."
    ),
    host=settings.host,
    port=settings.port,
    stateless_http=True,
    json_response=False,
    transport_security=TransportSecuritySettings(
        enable_dns_rebinding_protection=True,
        allowed_hosts=settings.allowed_hosts,
        allowed_origins=settings.allowed_origins,
    ),
)


class FavoritesForm(BaseModel):
    categories: dict[str, list[str]]
    category: Category = "Food"
    favorite: str = "Sushi"


class FavoriteSelection(BaseModel):
    category: Category
    favorite: str
    message: str


@mcp.resource(
    UI_URI,
    name="favorites_form",
    title="My Favorites",
    description="An interactive form for sharing a favorite with the agent.",
    mime_type=UI_MIME,
    meta={"ui": {
        "prefersBorder": False,
        "csp": {"connectDomains": [], "resourceDomains": []},
    }},
)
def favorites_form() -> str:
    return (WEB / "favorites.html").read_text(encoding="utf-8")


@mcp.tool(
    title="Show My Favorites form",
    meta={"ui": {"resourceUri": UI_URI}},
    annotations=ToolAnnotations(readOnlyHint=True, openWorldHint=False),
)
def show_favorites() -> FavoritesForm:
    """Open the My Favorites form so the user can choose Food, Drink, or Hobby.

    Use when the user asks to choose, save, or share a favorite, or to open the
    favorites form. The user must press Save favorite to share their choice.
    """
    return FavoritesForm(categories={key: list(values) for key, values in CHOICES.items()})


@mcp.tool(
    title="Validate favorite selection",
    meta={"ui": {"visibility": ["app"]}},
    annotations=ToolAnnotations(readOnlyHint=True, openWorldHint=False),
)
def save_favorite(category: Category, favorite: str) -> FavoriteSelection:
    """Validate a form submission before the app shares it in the conversation.

    Does not persist data. The app must send the returned message using
    ui/message; a successful tool call alone does not deliver a chat message.
    """
    if favorite not in CHOICES[category]:
        raise ValueError(f"Choose a valid favorite for {category}.")
    return FavoriteSelection(
        category=category,
        favorite=favorite,
        message=f"My favorite {category.lower()} is {favorite}.",
    )


@mcp.custom_route("/health", methods=["GET"])
async def health(_request: Request) -> JSONResponse:
    return JSONResponse({"status": "ok"})


@mcp.custom_route("/preview", methods=["GET"])
async def preview(_request: Request) -> HTMLResponse:
    return HTMLResponse((WEB / "preview.html").read_text(encoding="utf-8"))


if __name__ == "__main__":
    mcp.run(transport="streamable-http")
