"""Dispatcher and driver lines for the taxi radio: Windows text-to-speech, then a walkie-talkie sound
(narrow band, overdrive, hiss, squelch). Writes Assets/Audio/Radio/<lang>_<key>.wav and radio_lines.json.

Russian uses the Irina (dispatcher) and Pavel (drivers) voices, English uses Zira. Uzbek players hear the Russian
recording with Uzbek subtitles (Windows has no Uzbek voice)."""
import json
import math
import os
import subprocess
import sys
import tempfile
import wave

import numpy as np

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
OUT = os.path.join(ROOT, "TaxiEmpire3D", "Assets", "Audio", "Radio")
RATE = 16000

# key: (speaker, Russian, English, Uzbek). Speaker "d" is the dispatcher, "m" another driver.
LINES = {
    "hello": ("d", "Диспетчерская на связи. Всем водителям — удачной смены!",
              "Dispatch here. Good shift, everybody!",
              "Dispetcherlik aloqada. Barcha haydovchilarga omadli smena!"),
    "order": ("d", "Есть новые заказы. Кто рядом — забирайте.",
              "New orders on the board. Whoever is near, take them.",
              "Yangi buyurtmalar bor. Kim yaqin bo‘lsa — oling."),
    "rushhour": ("d", "Внимание всем бортам: начался час пик. Тариф повышен, заказов много.",
                 "Attention all cars: rush hour has started. Fares are up and there is plenty of work.",
                 "Barcha mashinalar diqqatiga: tig‘iz soat boshlandi. Tarif oshirildi, buyurtmalar ko‘p."),
    "night": ("d", "Ночной тариф включён. Будьте внимательны на дорогах.",
              "The night tariff is on. Take care on the roads.",
              "Tungi tarif yoqildi. Yo‘llarda ehtiyot bo‘ling."),
    "badweather": ("d", "На улице непогода, тариф повышен. Держите дистанцию.",
                   "Bad weather outside, fares are up. Keep your distance.",
                   "Havo yomon, tarif oshirildi. Masofani saqlang."),
    "snow": ("d", "Идёт снег, дороги скользкие. Тормозите заранее!",
             "It is snowing and the roads are slippery. Brake early!",
             "Qor yog‘moqda, yo‘llar sirpanchiq. Oldindan tormoz bering!"),
    "concert": ("d", "Внимание! Начинается концерт. У места проведения много пассажиров, тариф в полтора раза выше.",
                "Attention! A concert is starting. Lots of passengers there, fares are one and a half times higher.",
                "Diqqat! Konsert boshlanmoqda. U yerda yo‘lovchilar ko‘p, tarif bir yarim baravar yuqori."),
    "football": ("d", "На стадионе футбольный матч! Болельщикам нужно такси, тариф в полтора раза выше.",
                 "There is a football match at the stadium! Fans need taxis, fares are one and a half times higher.",
                 "Stadionda futbol o‘yini! Muxlislarga taksi kerak, tarif bir yarim baravar yuqori."),
    "sale": ("d", "В торговом центре большая распродажа. Покупателям нужно такси, заказы с надбавкой.",
             "A big sale at the shopping mall. Shoppers need taxis, orders pay extra.",
             "Savdo markazida katta chegirmalar. Xaridorlarga taksi kerak, buyurtmalar ustamali."),
    "newyear": ("d", "С наступающим Новым годом! Праздничный тариф уже действует.",
                "Happy New Year! The holiday tariff is on.",
                "Yangi yil muborak! Bayram tarifi amalda."),
    "navruz": ("d", "С праздником Навруз! Праздничный тариф уже действует.",
               "Happy Navruz! The holiday tariff is on.",
               "Navro‘z bayrami muborak! Bayram tarifi amalda."),
    "chatter1": ("m", "Тридцать второй на связи, еду на вокзал.",
                 "Thirty-two here, heading for the station.",
                 "O‘ttiz ikkinchi aloqada, vokzalga ketyapman."),
    "chatter2": ("m", "Пробка на проспекте Столицы, объезжайте по Садовой.",
                 "Traffic jam on Capital Avenue, go round by Garden Street.",
                 "Poytaxt shohko‘chasida tirbandlik, Bog‘ ko‘chasidan aylanib o‘ting."),
    "chatter3": ("d", "Двенадцатый, ваш клиент ждёт у торгового центра.",
                 "Twelve, your client is waiting at the mall.",
                 "O‘n ikkinchi, mijozingiz savdo markazi oldida kutyapti."),
    "chatter4": ("m", "Понял, через пять минут буду.",
                 "Copy that, five minutes.",
                 "Tushundim, besh daqiqada yetib boraman."),
    "chatter5": ("d", "Напоминаю: не превышайте скорость, на перекрёстках камеры.",
                 "A reminder: keep to the speed limit, there are cameras at the junctions.",
                 "Eslatma: tezlikni oshirmang, chorrahalarda kameralar bor."),
    "chatter6": ("m", "Кто-нибудь у вокзала? Там пассажиров полно.",
                 "Anyone near the station? It is full of passengers.",
                 "Vokzal yonida kim bor? U yerda yo‘lovchi juda ko‘p."),
}

PS = r"""
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Speech
$null = [Windows.Media.SpeechSynthesis.SpeechSynthesizer,Windows.Media.SpeechSynthesis,ContentType=WindowsRuntime]
$null = [Windows.Storage.Streams.DataReader,Windows.Storage.Streams,ContentType=WindowsRuntime]
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
function Await($op, $type) { $t = $asTask.MakeGenericMethod($type).Invoke($null, @($op)); $t.Wait(); $t.Result }
$jobs = Get-Content -Raw -Encoding UTF8 $args[0] | ConvertFrom-Json
foreach ($job in $jobs) {
  if ($job.voice -eq 'Zira' -or $job.voice -eq 'Irina') {
    $s = New-Object System.Speech.Synthesis.SpeechSynthesizer
    $s.SelectVoice('Microsoft ' + $job.voice + ' Desktop')
    $s.Rate = $job.rate
    $s.SetOutputToWaveFile($job.out)
    $s.Speak($job.text)
    $s.Dispose()
  } else {
    $w = New-Object Windows.Media.SpeechSynthesis.SpeechSynthesizer
    $w.Voice = [Windows.Media.SpeechSynthesis.SpeechSynthesizer]::AllVoices | Where-Object { $_.DisplayName -like ('*' + $job.voice + '*') } | Select-Object -First 1
    $w.Options.SpeakingRate = 1.12
    $stream = Await ($w.SynthesizeTextToStreamAsync($job.text)) ([Windows.Media.SpeechSynthesis.SpeechSynthesisStream])
    $size = [uint32]$stream.Size
    $reader = New-Object Windows.Storage.Streams.DataReader($stream.GetInputStreamAt(0))
    $null = Await ($reader.LoadAsync($size)) ([uint32])
    $bytes = New-Object byte[] $size
    $reader.ReadBytes($bytes)
    [IO.File]::WriteAllBytes($job.out, $bytes)
  }
}
"""


def read_wav(path):
    with wave.open(path, "rb") as w:
        n, ch, width, rate = w.getnframes(), w.getnchannels(), w.getsampwidth(), w.getframerate()
        raw = w.readframes(n)
    data = np.frombuffer(raw, dtype=np.int16 if width == 2 else np.uint8).astype(np.float64)
    if width == 1:
        data = (data - 128) * 256
    data = data.reshape(-1, ch).mean(1) / 32768.0
    t = np.arange(0, len(data) / rate, 1 / RATE)
    return np.interp(t, np.arange(len(data)) / rate, data)


def biquad(x, kind, f, q=0.707):
    w = 2 * math.pi * f / RATE
    a = math.sin(w) / (2 * q)
    c = math.cos(w)
    if kind == "hp":
        b0, b1, b2 = (1 + c) / 2, -(1 + c), (1 + c) / 2
    else:
        b0, b1, b2 = (1 - c) / 2, 1 - c, (1 - c) / 2
    a0, a1, a2 = 1 + a, -2 * c, 1 - a
    b0, b1, b2, a1, a2 = b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0
    y = np.zeros_like(x)
    x1 = x2 = y1 = y2 = 0.0
    for i, v in enumerate(x):
        out = b0 * v + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        x2, x1, y2, y1 = x1, v, y1, out
        y[i] = out
    return y


def radio(voice, seed):
    rng = np.random.default_rng(seed)
    v = voice / (np.abs(voice).max() + 1e-9)
    # trim the silence the voices leave at both ends
    loud = np.where(np.abs(v) > 0.02)[0]
    if len(loud):
        v = v[max(0, loud[0] - 400): loud[-1] + 800]
    for _ in range(2):
        v = biquad(v, "hp", 380)
        v = biquad(v, "lp", 2900)
    v = np.tanh(v * 3.2) / np.tanh(3.2)
    def hiss(n, level):
        h = rng.standard_normal(n)
        h = biquad(biquad(h, "hp", 900), "lp", 5000)
        return h / (np.abs(h).max() + 1e-9) * level
    pad = int(0.16 * RATE)
    open_burst = hiss(pad, 0.32) * np.linspace(1, 0.15, pad)
    tail = int(0.22 * RATE)
    close_burst = hiss(tail, 0.38) * np.concatenate([np.ones(tail // 3), np.linspace(1, 0, tail - tail // 3)])
    body = v * 0.82 + hiss(len(v), 0.045)
    # a little crackle
    for k in rng.integers(0, len(body), max(1, len(body) // 4000)):
        body[k:k + 40] += rng.standard_normal(min(40, len(body) - k)) * 0.25
    click = np.zeros(int(0.02 * RATE))
    click[:30] = np.linspace(0.6, 0, 30)
    out = np.concatenate([click, open_burst, body, close_burst])
    return np.clip(out * 0.9, -1, 1)


def write_wav(path, x):
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes((x * 32767).astype(np.int16).tobytes())


def main():
    os.makedirs(OUT, exist_ok=True)
    tmp = tempfile.mkdtemp()
    jobs = []
    for key, (who, ru, en, uz) in LINES.items():
        jobs.append({"key": key, "lang": "ru", "voice": "Irina" if who == "d" else "Pavel", "text": ru, "rate": 1,
                     "out": os.path.join(tmp, "ru_" + key + ".wav")})
        jobs.append({"key": key, "lang": "en", "voice": "Zira", "text": en, "rate": 1,
                     "out": os.path.join(tmp, "en_" + key + ".wav")})
    with open(os.path.join(tmp, "jobs.json"), "w", encoding="utf-8") as f:
        json.dump(jobs, f, ensure_ascii=False)
    script = os.path.join(tmp, "speak.ps1")
    with open(script, "w", encoding="utf-8-sig") as f:
        f.write(PS)
    subprocess.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script, os.path.join(tmp, "jobs.json")], check=True)
    for k, job in enumerate(jobs):
        x = radio(read_wav(job["out"]), k)
        write_wav(os.path.join(OUT, job["lang"] + "_" + job["key"] + ".wav"), x)
    with open(os.path.join(OUT, "radio_lines.json"), "w", encoding="utf-8") as f:
        json.dump({"lines": [{"key": k, "speaker": v[0], "ru": v[1], "en": v[2], "uz": v[3]} for k, v in LINES.items()]}, f, ensure_ascii=False, indent=1)
    print(len(jobs), "lines in", os.path.normpath(OUT))


if __name__ == "__main__":
    sys.exit(main())
