// Microphone for the taxi radio in the browser: 8 kHz mono samples, read by RadioMic.cs.
mergeInto(LibraryManager.library, {
  TaxiMic_Start: function () {
    var m = window.taxiMic || (window.taxiMic = { state: 0, buf: [], on: false, ctx: null });
    m.on = true;
    if (m.state === 2) { if (m.ctx && m.ctx.state === "suspended") m.ctx.resume(); return 1; }
    if (m.state === 1) return 1;
    if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) { m.state = -1; return 0; }
    m.state = 1;
    navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true, autoGainControl: true } })
      .then(function (stream) {
        var Ctx = window.AudioContext || window.webkitAudioContext;
        var ctx = new Ctx();
        var src = ctx.createMediaStreamSource(stream);
        var proc = ctx.createScriptProcessor(2048, 1, 1);
        var ratio = ctx.sampleRate / 8000, acc = 0, sum = 0, cnt = 0;
        proc.onaudioprocess = function (e) {
          if (!m.on) return;
          var input = e.inputBuffer.getChannelData(0);
          for (var i = 0; i < input.length; i++) {
            sum += input[i]; cnt++; acc += 1;
            if (acc >= ratio) { acc -= ratio; m.buf.push(sum / cnt); sum = 0; cnt = 0; }
          }
          if (m.buf.length > 8000 * 15) m.buf.splice(0, m.buf.length - 8000 * 15);
        };
        src.connect(proc);
        proc.connect(ctx.destination);   // nothing is written to the output, so it stays silent
        if (ctx.state === "suspended") ctx.resume();
        m.ctx = ctx; m.stream = stream; m.state = 2;
      })
      .catch(function () { m.state = -1; m.on = false; });
    return 1;
  },

  TaxiMic_Stop: function () {
    if (window.taxiMic) window.taxiMic.on = false;
  },

  // 0 idle, 1 asking for permission, 2 live, -1 refused or missing
  TaxiMic_State: function () {
    return window.taxiMic ? window.taxiMic.state : 0;
  },

  TaxiMic_Read: function (ptr, max) {
    var m = window.taxiMic;
    if (!m || !m.buf.length) return 0;
    var n = Math.min(max, m.buf.length);
    var base = ptr >> 2;
    for (var i = 0; i < n; i++) HEAPF32[base + i] = m.buf[i];
    m.buf.splice(0, n);
    return n;
  }
});
