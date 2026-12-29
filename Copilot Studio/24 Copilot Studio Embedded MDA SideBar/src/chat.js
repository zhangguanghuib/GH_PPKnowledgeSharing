import { PublicClientApplication } from "@azure/msal-browser";
import { Activity } from "@microsoft/agents-activity";
import { ConnectionSettings, CopilotStudioClient, ScopeHelper } from "@microsoft/agents-copilotstudio-client";
import DOMPurify from "dompurify";
import { marked } from "marked";
import { assertUnchanged, formatMessage, getAccountContext } from "./account-context";

const settings = new ConnectionSettings({
  directConnectUrl: "https://7d960d8d193ae3bb96521cb6f6acb7.8a.environment.api.powerplatform.com/copilotstudio/dataverse-backed/authenticated/bots/ghz_PyTorchAgent/conversations?api-version=2022-03-01-preview"
});
const identity = new PublicClientApplication({
  auth: {
    clientId: "f3b67d27-08a6-4aea-a0a7-4f283326b2bc",
    authority: "https://login.microsoftonline.com/50e627b2-4aa4-4b2f-a97f-a00e384850ca",
    redirectUri: "https://org420db4c6.crm5.dynamics.com/main.aspx"
  },
  cache: { cacheLocation: "sessionStorage" }
});
const scopes = [ScopeHelper.getScopeFromSettings(settings)];
const messages = document.querySelector("#messages");
const status = document.querySelector("#status");
const signIn = document.querySelector("#sign-in");
const composer = document.querySelector("#composer");
const input = document.querySelector("#message");
const send = document.querySelector("#send");
let account;
let conversationId;
let conversationAccount;
let busy = false;

function showMessage(text, user = false) {
  const element = document.createElement("div");
  element.className = user ? "message user" : "message";
  if (user) element.textContent = text;
  else element.innerHTML = DOMPurify.sanitize(marked.parse(text));
  messages.append(element);
  messages.scrollTop = messages.scrollHeight;
}

function showActivities(activities) {
  for (const activity of activities) {
    if (activity.type !== "message") continue;
    if (activity.text) showMessage(activity.text);
    if (activity.attachments?.length || activity.suggestedActions?.actions?.length) {
      showMessage("This response includes interactive content that this sidebar cannot display. Open the agent in Copilot Studio to continue.");
    }
  }
}

async function getClient(interactive = false) {
  let token;
  try {
    if (!account) throw new Error("Sign-in required.");
    token = await identity.acquireTokenSilent({ account, scopes });
  } catch (error) {
    if (!interactive) throw error;
    token = await identity.acquireTokenPopup({ scopes, account });
    account = token.account;
  }
  return new CopilotStudioClient(settings, token.accessToken);
}

signIn.addEventListener("click", async () => {
  signIn.disabled = true;
  status.textContent = "Signing in...";
  try {
    await identity.initialize();
    const result = await identity.loginPopup({ scopes, prompt: "select_account" });
    account = result.account;
    const client = await getClient(true);
    const response = await client.startConversationWithResponse(true);
    if (!response.conversationId) throw new Error("The agent did not return a conversation ID.");
    conversationId = response.conversationId;
    conversationAccount = undefined;
    showActivities(response.activities);
    signIn.hidden = true;
    composer.hidden = false;
    status.textContent = "Connected.";
    input.focus();
  } catch (error) {
    console.error("Agent sign-in or connection failed.", error);
    status.textContent = `Unable to connect: ${error.message || String(error)}`;
    signIn.disabled = false;
  }
});

composer.addEventListener("submit", async (event) => {
  event.preventDefault();
  const text = input.value.trim();
  if (!text || busy) return;
  busy = true;
  send.disabled = true;
  input.disabled = true;
  status.textContent = "Waiting for the agent...";
  let offerSignIn = false;
  try {
    const bridge = window.top.AccountAgentContext;
    if (!bridge) throw new Error("Account context is unavailable. Reopen the Account form and try again.");
    const context = await getAccountContext(bridge, window.parent.Xrm.WebApi);
    offerSignIn = true;
    const client = await getClient(false);
    offerSignIn = false;
    if (conversationAccount && conversationAccount !== context.snapshot.instance) {
      const response = await client.startConversationWithResponse(true);
      if (!response.conversationId) throw new Error("The agent did not return a conversation ID.");
      conversationId = response.conversationId;
      messages.replaceChildren();
      showMessage("Account changed. Started a new conversation.");
      showActivities(response.activities);
    }
    assertUnchanged(context.snapshot, bridge.getSnapshot());
    const activity = new Activity("message");
    activity.text = formatMessage(text, context.details);
    activity.conversation = { id: conversationId };
    conversationAccount = context.snapshot.instance;
    showMessage(text, true);
    input.value = "";
    offerSignIn = true;
    const response = await client.executeWithResponse(activity, conversationId);
    showActivities(response.activities);
    status.textContent = "Connected.";
  } catch (error) {
    console.error("Agent message failed.", error);
    status.textContent = `Message failed: ${error.message || String(error)}${offerSignIn ? ". Sign in again if your session expired." : ""}`;
    if (offerSignIn) {
      signIn.hidden = false;
      signIn.disabled = false;
    }
  } finally {
    busy = false;
    send.disabled = false;
    input.disabled = false;
    input.focus();
  }
});
