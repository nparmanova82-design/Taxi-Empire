// WebSockets for the browser build: messages wait in a queue that the game reads every frame.
var TaxiNet = {
  $taxiSockets: { next: 1, all: {} },

  TaxiNetOpen: function (urlPtr) {
    var url = UTF8ToString(urlPtr);
    var id = taxiSockets.next++;
    var s = { inbox: [], state: 0, ws: null };
    taxiSockets.all[id] = s;
    try {
      s.ws = new WebSocket(url);
    } catch (e) {
      s.state = 3;
      return id;
    }
    s.ws.onopen = function () { s.state = 1; };
    s.ws.onmessage = function (e) { if (typeof e.data === "string") s.inbox.push(e.data); };
    s.ws.onclose = function () { s.state = 3; };
    s.ws.onerror = function () { s.state = 3; };
    return id;
  },

  // 0 connecting, 1 open, 3 closed
  TaxiNetState: function (id) {
    var s = taxiSockets.all[id];
    return s ? s.state : 3;
  },

  TaxiNetSend: function (id, textPtr) {
    var s = taxiSockets.all[id];
    if (s && s.state === 1) s.ws.send(UTF8ToString(textPtr));
  },

  TaxiNetReceive: function (id) {
    var s = taxiSockets.all[id];
    if (!s || s.inbox.length === 0) return 0;
    var text = s.inbox.shift();
    var size = lengthBytesUTF8(text) + 1;
    var buffer = _malloc(size);
    stringToUTF8(text, buffer, size);
    return buffer;
  },

  TaxiNetClose: function (id) {
    var s = taxiSockets.all[id];
    if (!s) return;
    try { if (s.ws) s.ws.close(); } catch (e) {}
    delete taxiSockets.all[id];
  },

  // the page stops swallowing the space bar while a name is being typed
  TaxiTyping: function (on) {
    window.taxiTyping = !!on;
  },

  // address of the game server, written by the page (config.js) so it can change without a new build
  TaxiServerUrl: function () {
    var url = (typeof window !== "undefined" && window.TAXI_SERVER) ? String(window.TAXI_SERVER) : "";
    var size = lengthBytesUTF8(url) + 1;
    var buffer = _malloc(size);
    stringToUTF8(url, buffer, size);
    return buffer;
  }
};

autoAddDeps(TaxiNet, "$taxiSockets");
mergeInto(LibraryManager.library, TaxiNet);
