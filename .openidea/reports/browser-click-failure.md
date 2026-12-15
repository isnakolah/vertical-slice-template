# Built-in browser: clicks and typing never reach the page

**Date:** 2026-12-09 · **Reporter:** agent session "Run API and test login in Swagger"

## Summary

In OpenIDEA's built-in browser, `browser_click` and `browser_type` fail on every element of every page. Each call
returns:

> `eN is no longer on the page (it changed or navigated since you read it): call browser_read or browser_find again.`

The page did not change. The action never reaches it. Reading the page works: `browser_navigate`, `browser_read`,
`browser_find`, `browser_screenshot`, `browser_console` and `browser_network` all work. Only the tools that act on an
element by its ref fail.

## What happens, step by step

1. `browser_navigate` opens the page and reports success.
2. `browser_read` or `browser_find` lists the elements with refs (`e1`, `e2`, …).
3. The very next call, `browser_click` or `browser_type` with one of those refs, fails with the error above.
4. Another `browser_read` straight away lists **the same elements under the same refs**, and nothing on the page has
   changed.

Retrying, re-reading the page first, opening the page again with `browser_navigate`, and choosing elements that are
on screen rather than off screen all give the same result.

## Evidence it's the browser tool, not the page

| Test | Result |
|---|---|
| Swagger UI (`https://localhost:57293/swagger`): operation rows, **Authorize**, the theme toggle, the "Skip to operations" link | Every click fails |
| Swagger UI: `browser_type` into the "Select a definition" dropdown | Fails |
| Whether the Swagger page reloads or re-renders | It doesn't: `browser_network` shows one request (`swagger.json`, 200), the console is empty, and screenshots show the same page throughout |
| **A bare three-element test page** (`http://127.0.0.1:8765/`: a heading, a button with an `onclick` handler, a text box), served from a temp folder with `python3 -m http.server` | Click fails. After the click, `browser_read` still shows the heading as "Not clicked", so the click never ran. Typing into the text box fails the same way |
| Refs between two reads | The same: `e2` is "Press me" before and after the failed click |

The bare page has no framework, no scripts besides one inline handler, and no DOM changes. The same failure there
rules out Swagger UI, React re-rendering and the API.

## Likely cause (for whoever owns the browser tools)

`browser_click` and `browser_type` seem to resolve refs against a different element map than `browser_read` and
`browser_find` fill in. Possibilities include a different frame or document, a map cleared between calls, or a
document id compared for a reload that never happened. The error message describes a stale ref, but the ref is not
stale.

## Side effect seen in the same session

Each `browser_navigate` to `https://localhost:57293/...` reported "Started VerticalSlice.Api: http". When the API was
already running from a terminal tab on that port, the IDE started its run configuration anyway. That second copy
crashed with `Failed to bind to address https://127.0.0.1:57293: address already in use` (exit code 134). The check
for whether the app is already running seems to miss a server started outside the run configuration, so the
configuration starts a second copy.

## Workaround used

The same requests went to the running API with `curl`: register, sign in, `GET /users/me` with the token. All
returned the documented responses. Driving Swagger UI by hand in the IDE's browser tab still works; only the agent's
click and type tools fail.

## To reproduce

1. Serve any static page on localhost, for example a heading and a button whose `onclick` changes the heading.
2. `browser_navigate` to it, then `browser_read`.
3. `browser_click` the button's ref. Expected: the heading changes. Actual: the stale-ref error, and the heading is
   unchanged in the next `browser_read`.
