# 001: The app is the website in a window

Decided 2026-12-24.

The app's window shows [highlr.com](https://highlr.com) (or the server given with `--site`), in WebView2, the browser that's part of
Windows. The account, the platforms, the thumbnails, the clips and the chat are the site's own pages. The app has no screens of its
own, but for a message box where there's no page: another Highlr is open, WebView2 is missing, closing during a stream.

- Only the site's pages open in the window. Any other address opens in the player's own browser, where its address bar shows.
- The site knows it's in the app by the browser's name: `HighlrApp/<version>`.
- While a page is in the window, the Go live tab works in any other browser too, a phone's say: the page passes on what the app
  says, and what the other one asks.
- When the browser in the window crashes, the app opens another one: a stream can always be stopped.

**Why.** A page can change at any moment, for everybody at once. A second interface would show the same things in another way, and
lag behind.
