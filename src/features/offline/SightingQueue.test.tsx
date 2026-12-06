import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { http, HttpResponse } from "msw";
import { afterEach, describe, expect, it, vi } from "vitest";
import App from "../../App";
import type { SightingInput } from "../../api/types";
import { accountApi, networkBack, networkDown, openAppOnline, savedOfflineCopy, savedSightingQueue } from "../../test/offline";
import { renderWithProviders } from "../../test/render";
import { server } from "../../test/server";

// The phone opens the app online once (which saves the offline copy), then records prices with no signal.
// Account "account-a" has 2% milk (Natrel 2% milk 2 L) and Maxi Laurier; prices show in €.

type SentSighting = SightingInput & { id: string };

const waiting = () => screen.queryByRole("region", { name: /^Waiting to send/ });
const waitingCount = (count: number) => waitFor(() => expect(waiting()).toHaveAccessibleName(`Waiting to send (${count})`));

/** On the Record screen: Natrel 2% milk 2 L at Maxi Laurier for `price`, saved. */
async function recordMilk(price: string) {
  await userEvent.type(await screen.findByLabelText("Find an Item"), "natrel");
  await userEvent.click(await screen.findByRole("button", { name: /^Natrel 2% milk 2 L/ }));
  await userEvent.selectOptions(screen.getByLabelText("Store"), "Maxi Laurier");
  await userEvent.type(screen.getByLabelText("Price on the tag"), price);
  await userEvent.click(screen.getByRole("button", { name: "Save" }));
}

/** Records the milk at each price with no network, each one waiting to send. */
async function recordOffline(...prices: string[]) {
  for (const price of prices) {
    await recordMilk(price);
    expect(await screen.findByText(`Waiting to send: Natrel 2% milk 2 L at Maxi Laurier: €${Number(price).toFixed(2)}`)).toBeInTheDocument();
  }
}

/** Opens the Record screen with no signal and records the milk at each price. */
async function recordWithNoSignal(...prices: string[]) {
  networkDown();
  const app = renderWithProviders(<App />, { route: "/record" });
  await recordOffline(...prices);
  return app;
}

const signOutPage = () => {
  const assign = vi.fn();
  vi.stubGlobal("location", { ...window.location, assign });
  return assign;
};

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("Sightings saved with no connection", () => {
  it("wait on the phone, listed with a count, and nothing is sent", async () => {
    const { sightings } = accountApi("account-a");
    await openAppOnline("account-a");

    await recordWithNoSignal("4", "5");

    await waitingCount(2);
    const list = waiting()!;
    const entries = within(list).getAllByRole("listitem");
    expect(entries.map((e) => e.textContent)).toEqual([
      "Natrel 2% milk 2 L at Maxi Laurier: €4.00",
      "Natrel 2% milk 2 L at Maxi Laurier: €5.00",
    ]);
    // Ready for the next price.
    expect(screen.getByLabelText("Find an Item")).toHaveValue("");
    expect(sightings.sightings).toEqual([]);
  });

  it("wait to send when the save gets no answer, and go out later under the same id", async () => {
    const { sightings } = accountApi("account-a");
    await openAppOnline("account-a");
    const tried: string[] = [];
    server.use(
      http.post(
        "/api/sightings",
        async ({ request }) => {
          tried.push(((await request.json()) as SentSighting).id);
          return HttpResponse.error();
        },
        { once: true },
      ),
    );
    renderWithProviders(<App />, { route: "/record" });

    await recordOffline("4");
    await waitingCount(1);
    networkBack();

    await waitFor(() => expect(waiting()).not.toBeInTheDocument());
    expect(sightings.sightings.map((s) => s.id)).toEqual(tried);
  });

  it("are sent in the order saved once the phone is back online, and the list empties", async () => {
    const { sightings } = accountApi("account-a");
    await openAppOnline("account-a");
    await recordWithNoSignal("4", "5", "6");

    networkBack();

    await waitFor(() => expect(waiting()).not.toBeInTheDocument());
    expect(sightings.sightings.map((s) => s.price)).toEqual([4, 5, 6]);
    expect(sightings.requests.map((r) => r.path)).toEqual(["/sightings", "/sightings", "/sightings"]);
    expect(await savedSightingQueue()).toEqual([]);
  });

  it("are sent exactly once and in order even when the connection drops after the server stored one", async () => {
    const { sightings } = accountApi("account-a");
    await openAppOnline("account-a");
    await recordWithNoSignal("4", "5", "6");
    const queued = (await savedSightingQueue()).map((e) => e.sighting.id);
    // The server stores the first one, but the answer never reaches the phone.
    server.use(
      http.post(
        "/api/sightings",
        async ({ request }) => {
          const body = (await request.json()) as SentSighting;
          sightings.sightings.push(body);
          return HttpResponse.error();
        },
        { once: true },
      ),
    );

    networkBack();
    await waitFor(() => expect(sightings.sightings).toHaveLength(1));
    await waitingCount(3);
    networkBack();

    await waitFor(() => expect(waiting()).not.toBeInTheDocument());
    expect(sightings.sightings.map((s) => s.id)).toEqual(queued);
    expect(sightings.sightings.map((s) => s.price)).toEqual([4, 5, 6]);
  });

  it("that the server refuses need attention with its reason, the rest are sent, and it can be discarded", async () => {
    const { sightings } = accountApi("account-a");
    await openAppOnline("account-a");
    await recordWithNoSignal("4", "5", "6");
    server.use(
      http.post("/api/sightings", async ({ request }) => {
        const body = (await request.clone().json()) as SentSighting;
        if (body.price === 5) return HttpResponse.json({ status: 400, detail: "That Store was removed." }, { status: 400 });
        return undefined;
      }),
    );

    networkBack();

    await waitFor(() => expect(sightings.sightings.map((s) => s.price)).toEqual([4, 6]));
    await waitingCount(1);
    const list = waiting()!;
    const entry = within(list).getByRole("listitem");
    expect(entry).toHaveTextContent("Natrel 2% milk 2 L at Maxi Laurier: €5.00");
    expect(entry).toHaveTextContent("Needs attention: That Store was removed.");

    await userEvent.click(within(entry).getByRole("button", { name: "Discard" }));

    await waitFor(() => expect(waiting()).not.toBeInTheDocument());
    expect(await savedSightingQueue()).toEqual([]);
  });
});

describe("An expired session", () => {
  it("stops sending, keeps the queue and the offline copy, and the Sightings go out after signing in again", async () => {
    const assign = signOutPage();
    const { sightings } = accountApi("account-a");
    await openAppOnline("account-a");
    const app = await recordWithNoSignal("4", "5");
    let expired = true;
    let refused = 0;
    server.use(
      http.post("/api/sightings", () => {
        if (!expired) return undefined;
        refused++;
        return new HttpResponse(null, { status: 401 });
      }),
    );

    networkBack();

    await waitFor(() => expect(assign).toHaveBeenCalledWith(expect.stringMatching(/^\/Account\/Login/)));
    expect(refused).toBe(1);
    expect(await savedSightingQueue()).toHaveLength(2);
    expect((await savedOfflineCopy())?.accountId).toBe("account-a");

    // Signed in again: the app opens anew.
    app.unmount();
    expired = false;
    renderWithProviders(<App />);

    await waitFor(() => expect(sightings.sightings.map((s) => s.price)).toEqual([4, 5]));
    await waitFor(async () => expect(await savedSightingQueue()).toEqual([]));
  });
});

describe("Signing out", () => {
  it("warns that waiting Sightings are discarded, then wipes them and the offline copy before signing out on the server", async () => {
    const assign = signOutPage();
    const { sightings } = accountApi("account-a");
    await openAppOnline("account-a");
    // The server is there, but the Sightings don't get through.
    server.use(http.post("/api/sightings", () => HttpResponse.error()));
    renderWithProviders(<App />, { route: "/record" });
    await recordOffline("4", "5");
    let onPhoneAtSignOut: unknown[] | undefined;
    server.use(
      http.post("/Account/Logout", async () => {
        onPhoneAtSignOut = [await savedOfflineCopy(), ...(await savedSightingQueue())];
        return new HttpResponse(null, { status: 302, headers: { Location: "/Account/Login" } });
      }),
    );

    await userEvent.click(screen.getByRole("button", { name: "Sign out" }));
    const warning = await screen.findByRole("alertdialog");
    expect(warning).toHaveTextContent("2 Sightings haven't been sent; signing out discards them");
    await userEvent.click(within(warning).getByRole("button", { name: "Cancel" }));
    await waitingCount(2);
    expect(assign).not.toHaveBeenCalled();

    await userEvent.click(screen.getByRole("button", { name: "Sign out" }));
    await userEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Sign out anyway" }));

    await waitFor(() => expect(assign).toHaveBeenCalledWith("/Account/Login"));
    expect(onPhoneAtSignOut).toEqual([undefined]);
    expect(await savedSightingQueue()).toEqual([]);
    expect(sightings.sightings).toEqual([]);
  });
});

describe("Another account's waiting Sightings", () => {
  it("are neither sent nor shown while a different account is signed in, and are kept for their own account", async () => {
    accountApi("account-b");
    await openAppOnline("account-b");
    const offline = await recordWithNoSignal("4");
    offline.unmount();
    networkBack();

    const a = accountApi("account-a");
    await openAppOnline("account-a");
    const home = renderWithProviders(<App />);
    expect(await screen.findByText("account-a@example.test")).toBeInTheDocument();

    expect(waiting()).not.toBeInTheDocument();
    expect(a.sightings.requests).toEqual([]);
    expect((await savedSightingQueue()).map((e) => e.accountId)).toEqual(["account-b"]);

    // Account b signs in again on this phone.
    home.unmount();
    const back = accountApi("account-b");
    renderWithProviders(<App />);
    await waitFor(() => expect(back.sightings.sightings.map((s) => s.price)).toEqual([4]));
    expect(a.sightings.sightings).toEqual([]);
  });
});
