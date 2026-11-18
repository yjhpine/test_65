-- SpriteForge: print frames, durations, tags and palette of a .aseprite as one JSON line.
-- Param: file (ASCII path).
local spr = app.open(app.params.file)
local dirs = {
  [AniDir.FORWARD] = "forward",
  [AniDir.REVERSE] = "reverse",
  [AniDir.PING_PONG] = "pingpong",
  [AniDir.PING_PONG_REVERSE] = "pingpong_reverse",
}
local out = { frames = #spr.frames, durations_ms = {}, tags = {}, palette = {} }
for i, f in ipairs(spr.frames) do
  out.durations_ms[i] = math.floor(f.duration * 1000 + 0.5)
end
for i, t in ipairs(spr.tags) do
  out.tags[i] = {
    name = t.name,
    from = t.fromFrame.frameNumber - 1,
    to = t.toFrame.frameNumber - 1,
    aniDir = dirs[t.aniDir] or tostring(t.aniDir),
    repeats = t.repeats,
  }
end
local pal = spr.palettes[1]
for i = 0, #pal - 1 do
  local c = pal:getColor(i)
  out.palette[i + 1] = string.format("%02x%02x%02x", c.red, c.green, c.blue)
end
print(json.encode(out))
