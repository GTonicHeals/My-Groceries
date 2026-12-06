// Passkeys on the server-rendered account pages. A button marked data-passkey="create" (passkeys page) or
// data-passkey="request" (sign-in page) runs the browser's WebAuthn ceremony between the server's options
// endpoint (data-options-url) and an ordinary form post: it fetches the options with the form's antiforgery
// token, asks the device (navigator.credentials.create / get), puts the credential JSON into the form's
// [data-passkey-credential] field and submits the form. The server checks everything; this only carries it.

const supported =
  typeof window.PublicKeyCredential === "function" && typeof navigator.credentials?.create === "function";

/** The conditional (autofill) sign-in waiting in the email field, cancelled when a button starts a ceremony. */
let conditional = null;

for (const button of document.querySelectorAll("button[data-passkey]")) {
  const form = button.form;
  if (!supported) {
    button.disabled = true;
    showError(form, "This browser can't use passkeys.");
    continue;
  }
  button.addEventListener("click", () => runCeremony(button, form));
}

offerPasskeyAutofill();

async function runCeremony(button, form) {
  conditional?.abort();
  showError(form, null);
  button.disabled = true;
  try {
    const options = await fetchOptions(button.dataset.optionsUrl, form);
    const credential =
      button.dataset.passkey === "create"
        ? await navigator.credentials.create({ publicKey: creationOptions(options) })
        : await navigator.credentials.get({ publicKey: requestOptions(options) });
    submitCredential(form, credential);
  } catch (error) {
    button.disabled = false;
    showError(form, describe(error));
  }
}

/** On the sign-in page, let the browser offer saved passkeys in the email field's autofill, where it can. */
async function offerPasskeyAutofill() {
  const button = document.querySelector("button[data-passkey='request']");
  if (!supported || !button || !(await PublicKeyCredential.isConditionalMediationAvailable?.())) return;

  conditional = new AbortController();
  const { signal } = conditional;
  try {
    const options = await fetchOptions(button.dataset.optionsUrl, button.form, signal);
    const credential = await navigator.credentials.get({ mediation: "conditional", signal, publicKey: requestOptions(options) });
    submitCredential(button.form, credential);
  } catch {
    // Cancelled, or a button took over: the buttons and the password still work.
  }
}

async function fetchOptions(url, form, signal) {
  const token = form.querySelector("input[name='__RequestVerificationToken']").value;
  const response = await fetch(url, {
    method: "POST",
    headers: { "X-CSRF-TOKEN": token },
    credentials: "same-origin",
    signal,
  });
  if (!response.ok) throw new Error(`The server refused the passkey request (${response.status}).`);
  return response.json();
}

function submitCredential(form, credential) {
  form.querySelector("[data-passkey-credential]").value = credentialJson(credential);
  form.submit();
}

function showError(form, message) {
  const el = form.querySelector("[data-passkey-error]");
  if (!el) return;
  el.textContent = message ?? "";
  el.hidden = !message;
}

function describe(error) {
  switch (error?.name) {
    case "NotAllowedError":
    case "AbortError":
      return "The passkey request was cancelled or timed out. Please try again.";
    case "InvalidStateError":
      return "This device already has a passkey for your account.";
    default:
      return "Passkeys didn't work this time. Please try again, or use your password.";
  }
}

// --- JSON <-> WebAuthn, with fallbacks for browsers that lack parse*FromJSON / toJSON -------------------

function creationOptions(json) {
  if (typeof PublicKeyCredential.parseCreationOptionsFromJSON === "function")
    return PublicKeyCredential.parseCreationOptionsFromJSON(json);
  return {
    ...json,
    challenge: fromBase64Url(json.challenge),
    user: { ...json.user, id: fromBase64Url(json.user.id) },
    excludeCredentials: (json.excludeCredentials ?? []).map((c) => ({ ...c, id: fromBase64Url(c.id) })),
  };
}

function requestOptions(json) {
  if (typeof PublicKeyCredential.parseRequestOptionsFromJSON === "function")
    return PublicKeyCredential.parseRequestOptionsFromJSON(json);
  return {
    ...json,
    challenge: fromBase64Url(json.challenge),
    allowCredentials: (json.allowCredentials ?? []).map((c) => ({ ...c, id: fromBase64Url(c.id) })),
  };
}

function credentialJson(credential) {
  if (typeof credential.toJSON === "function") return JSON.stringify(credential);
  const r = credential.response;
  const response = r.attestationObject
    ? {
        clientDataJSON: toBase64Url(r.clientDataJSON),
        attestationObject: toBase64Url(r.attestationObject),
        transports: r.getTransports?.() ?? [],
      }
    : {
        clientDataJSON: toBase64Url(r.clientDataJSON),
        authenticatorData: toBase64Url(r.authenticatorData),
        signature: toBase64Url(r.signature),
        userHandle: r.userHandle ? toBase64Url(r.userHandle) : null,
      };
  return JSON.stringify({
    id: credential.id,
    rawId: toBase64Url(credential.rawId),
    type: credential.type,
    authenticatorAttachment: credential.authenticatorAttachment ?? null,
    response,
    clientExtensionResults: credential.getClientExtensionResults(),
  });
}

function fromBase64Url(value) {
  const base64 = value.replace(/-/g, "+").replace(/_/g, "/").padEnd(Math.ceil(value.length / 4) * 4, "=");
  return Uint8Array.from(atob(base64), (c) => c.charCodeAt(0));
}

function toBase64Url(buffer) {
  const bytes = new Uint8Array(buffer);
  let binary = "";
  for (const b of bytes) binary += String.fromCharCode(b);
  return btoa(binary).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}
