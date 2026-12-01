-- SpriteForge: build a .aseprite from numbered PNG frames.
-- Params: dir (ASCII folder with f000.png..), count, fps, tag, palette (rrggbb,...), loop (1/0).
-- Writes <dir>/out.aseprite.
local p = app.params
local dir = p.dir
local count = tonumber(p.count)
local fps = tonumber(p.fps)

local function framePath(i)
  return string.format("%s/f%03d.png", dir, i)
end

local first = Image{ fromFile = framePath(0) }
local spr = Sprite(first.width, first.height, ColorMode.RGB)
local layer = spr.layers[1]

for i = 0, count - 1 do
  local frame = spr.frames[1]
  if i > 0 then
    frame = spr:newEmptyFrame(i + 1)
  end
  spr:newCel(layer, frame, Image{ fromFile = framePath(i) }, Point(0, 0))
  frame.duration = 1 / fps
end

local tag = spr:newTag(1, count)
tag.name = p.tag
tag.aniDir = AniDir.FORWARD
if p.loop == "1" then
  tag.repeats = 0
else
  tag.repeats = 1
end

local hex = {}
for h in string.gmatch(p.palette or "", "%x%x%x%x%x%x") do
  table.insert(hex, h)
end
if #hex > 0 then
  local pal = Palette(#hex)
  for i, h in ipairs(hex) do
    pal:setColor(i - 1, Color{ r = tonumber(h:sub(1, 2), 16), g = tonumber(h:sub(3, 4), 16),
                               b = tonumber(h:sub(5, 6), 16), a = 255 })
  end
  spr:setPalette(pal)
end

spr:saveAs(dir .. "/out.aseprite")
