-- The app's hand in its OBS: it makes the scene as the app wants it, and says how the stream goes (twice a second) and how loud everything on it is
-- (20 times a second).
--
-- Over a pipe: OBS's own remote control listens on the network, and Windows' firewall would ask the player about that.
-- It runs while OBS makes the picture, so it never waits: only what's in the pipe already is read.

local obs, ffi, bit = obslua, require("ffi"), require("bit")

ffi.cdef [[
  void *CreateFileA(const char *name, uint32_t access, uint32_t share, void *security, uint32_t create, uint32_t flags, void *template);
  int PeekNamedPipe(void *pipe, void *buffer, uint32_t size, uint32_t *read, uint32_t *there, uint32_t *left);
  int ReadFile(void *pipe, void *buffer, uint32_t size, uint32_t *read, void *overlapped);
  int WriteFile(void *pipe, const char *text, uint32_t size, uint32_t *written, void *overlapped);

  typedef struct { float *samples[6][8]; } audio_mix; // what goes out of a source now: 6 tracks, 8 channels
  void *obs_get_source_by_name(const char *name);
  void obs_source_release(void *source);
  bool obs_source_muted(const void *source);
  bool obs_source_audio_pending(const void *source);
  void obs_source_get_audio_mix(const void *source, audio_mix *audio);
]]

local READ_WRITE, EXISTING = 0xC0000000, 3
local STEREO, SAMPLES = 2, 1024
local TOP_LEFT = 5
local MOMENT = 0.0495 -- seconds: three frames of 60 a second

local libobs = ffi.load("obs")
local audio = ffi.new("audio_mix")
local count = ffi.new("uint32_t[1]")
local text, number, yes = obs.obs_data_get_string, obs.obs_data_get_double, obs.obs_data_get_bool
local pipe
local half = "" -- a line that isn't all there yet
local wanted -- a scene that's still to be made
local there = {} -- what's in the scene, by its name: its kind, how it's set, its filters, and how loud it was since that was said last
local passed = 0 -- seconds since then
local bitrate, times -- what's asked for during the stream (kbit/s), and how often OBS is still to hear it

local function say(line)
  ffi.C.WriteFile(pipe, line .. "\n", #line + 1, count, nil)
end

local function heard()
  if ffi.C.PeekNamedPipe(pipe, nil, 0, nil, count, nil) == 0 or count[0] == 0 then
    return ""
  end
  local size = count[0]
  local buffer = ffi.new("char[?]", size)
  ffi.C.ReadFile(pipe, buffer, size, count, nil)
  return ffi.string(buffer, count[0])
end

-- does it with each thing in a list, its settings beside it
local function each(data, list, act)
  local all = obs.obs_data_get_array(data, list)
  for i = 0, obs.obs_data_array_count(all) - 1 do
    local one = obs.obs_data_array_item(all, i)
    local settings = obs.obs_data_get_obj(one, "settings")
    act(one, settings)
    obs.obs_data_release(settings)
    obs.obs_data_release(one)
  end
  obs.obs_data_array_release(all)
end

-- the newest OBS has of a kind; nil, and said, when it has none: some filters need more on the PC
local function newest(kind)
  local id = obs.obs_get_latest_input_type_id(kind)
  if id == nil then
    say("wrong OBS has no " .. kind .. " here")
  end
  return id
end

local function unfilter(source, name)
  local old = obs.obs_source_get_filter_by_name(source, name)
  if old ~= nil then
    obs.obs_source_filter_remove(source, old)
    obs.obs_source_release(old)
  end
end

-- a source's filters as they're wanted: what's new is made, what's set another way changed, the rest goes
local function filter(source, was, one)
  local now, order = {}, {}
  each(one, "filters", function(filter, settings)
    local name, kind, set, before = text(filter, "name"), text(filter, "kind"), obs.obs_data_get_json(settings), was[text(filter, "name")]
    local mine
    if before and before.kind == kind then
      mine = obs.obs_source_get_filter_by_name(source, name)
      if before.set ~= set then
        obs.obs_source_reset_settings(mine, settings)
      end
    else
      unfilter(source, name)
      local id = newest(kind)
      if id == nil then
        return
      end
      mine = obs.obs_source_create_private(id, name, settings)
      obs.obs_source_filter_add(source, mine)
    end
    now[name] = {kind = kind, set = set}
    order[#order + 1] = mine
  end)
  for name in pairs(was) do
    if not now[name] then
      unfilter(source, name)
    end
  end
  for i = #order, 1, -1 do -- OBS counts them from the last one
    obs.obs_source_filter_set_index(source, order[i], #order - i)
    obs.obs_source_release(order[i])
  end
  return now
end

-- the names of what's in the scene, from the back to the front
local function names(scene)
  local items, all = obs.obs_scene_enum_items(scene), {}
  for i, item in ipairs(items) do
    all[i] = obs.obs_source_get_name(obs.obs_sceneitem_get_source(item))
  end
  obs.sceneitem_list_release(items)
  return all
end

-- what's in another place than it should be comes back in front, one after the other. Not moved: OBS's window hangs over that while it's still taking
-- in what's new
local function sort(scene, order)
  local is, right = names(scene), true
  for i, name in ipairs(order) do
    right = right and is[i] == name
    if not right then
      local source = obs.obs_get_source_by_name(name)
      obs.obs_sceneitem_remove(obs.obs_scene_find_source(scene, name))
      obs.obs_scene_add(scene, source)
      obs.obs_source_release(source)
    end
  end
end

local function place(scene, one)
  local item = obs.obs_scene_find_source(scene, text(one, "name"))
  if item == nil then
    return
  end
  local where, at, size = obs.obs_data_get_obj(one, "place"), obs.vec2(), obs.vec2()
  at.x, at.y, size.x, size.y = number(where, "x"), number(where, "y"), number(where, "width"), number(where, "height")
  obs.obs_data_release(where)
  obs.obs_sceneitem_set_alignment(item, TOP_LEFT)
  obs.obs_sceneitem_set_pos(item, at)
  obs.obs_sceneitem_set_bounds_type(item, obs.OBS_BOUNDS_SCALE_INNER)
  obs.obs_sceneitem_set_bounds(item, size)
  obs.obs_sceneitem_set_scale_filter(item, obs.OBS_SCALE_LANCZOS)
end

local function drop(scene, name)
  local item = obs.obs_scene_find_source(scene, name)
  if item ~= nil then
    obs.obs_sceneitem_remove(item)
  end
end

-- the scene as it's wanted, in the same way: what was there already goes on without a break
local function make(shown, json)
  local scene, data, now, order = obs.obs_scene_from_source(shown), obs.obs_data_create_from_json(json), {}, {}
  each(data, "sources", function(one, settings)
    local name, kind, set, was = text(one, "name"), text(one, "kind"), obs.obs_data_get_json(settings), there[text(one, "name")]
    local source
    if was and was.kind == kind then
      source = obs.obs_get_source_by_name(name)
      if was.set ~= set then
        obs.obs_source_reset_settings(source, settings)
      end
    else
      drop(scene, name)
      local id = newest(kind)
      if id == nil then
        return
      end
      source, was = obs.obs_source_create(id, name, settings, nil), {filters = {}}
      obs.obs_scene_add(scene, source)
    end
    obs.obs_source_set_muted(source, yes(one, "muted"))
    obs.obs_source_set_volume(source, 10 ^ (number(one, "volume") / 20))
    obs.obs_source_set_sync_offset(source, number(one, "delay") * 1000000 + 1) -- from 0, OBS does nothing with another one
    obs.obs_source_set_flags(source, yes(one, "mono") and obs.OBS_SOURCE_FLAG_FORCE_MONO or 0)
    now[name] = {
      kind = kind, set = set, filters = filter(source, was.filters, one), loudest = 0,
      heard = bit.band(obs.obs_source_get_output_flags(source), obs.OBS_SOURCE_AUDIO) ~= 0,
    }
    obs.obs_source_release(source)
    order[#order + 1] = name
  end)
  for name in pairs(there) do
    if not now[name] then
      drop(scene, name)
    end
  end
  there = now
  sort(scene, order)
  each(data, "sources", function(one)
    place(scene, one)
  end)
  obs.obs_data_release(data)
end

local orders = {
  stop = function()
    obs.obs_frontend_streaming_stop()
  end,
  scene = function(json)
    wanted = json
  end,
  bitrate = function(kbps)
    bitrate, times = tonumber(kbps), 2 -- AMD's encoder lets the first time go by
  end,
}

local function try(act, about)
  local fine, why = pcall(act, about)
  if not fine then
    say("wrong " .. tostring(why):gsub("%s+", " "))
  end
end

local function obey()
  half = half .. heard()
  local lines = half:match("^.*\n")
  if lines then
    half = half:sub(#lines + 1)
    for order, about in lines:gmatch("(%a+) ?([^\n]*)\n") do
      try(orders[order], about)
    end
  end
  local shown = wanted and obs.obs_frontend_get_current_scene()
  if shown then -- there's none until OBS is all there
    local json = wanted
    wanted = nil
    try(function() make(shown, json) end)
    obs.obs_source_release(shown)
  end
end

-- its loudest sample since the last time. With every frame, so none of the sound is missed: it comes in pieces that last longer
local function listen(name, one)
  local source = libobs.obs_get_source_by_name(name)
  if source ~= nil then
    if not (libobs.obs_source_audio_pending(source) or libobs.obs_source_muted(source)) then
      libobs.obs_source_get_audio_mix(source, audio)
      for channel = 0, STEREO - 1 do
        local samples = audio.samples[0][channel]
        for i = 0, SAMPLES - 1 do
          one.loudest = math.max(one.loudest, math.abs(samples[i]))
        end
      end
    end
    libobs.obs_source_release(source)
  end
end

function script_tick(seconds)
  obey()
  passed = passed + seconds
  local all, now = {}, passed >= MOMENT
  for name, one in pairs(there) do
    if one.heard then
      listen(name, one)
      if now then -- in hundred thousandths of what's as loud as can be
        all[#all + 1] = string.format('"%s":%d', name, one.loudest * 100000)
        one.loudest = 0
      end
    end
  end
  if now then
    say("loud {" .. table.concat(all, ",") .. "}")
    passed = 0
  end
end

-- OBS lowers the bitrate by itself while the line can't keep up, then goes back to the one the stream began with: not over what was asked since
local function keep(output)
  local encoder = obs.obs_output_get_video_encoder(output)
  local settings = obs.obs_encoder_get_settings(encoder)
  if times > 0 or obs.obs_data_get_int(settings, "bitrate") > bitrate then
    obs.obs_data_set_int(settings, "bitrate", bitrate)
    obs.obs_encoder_update(encoder, settings)
    times = times - 1
  end
  obs.obs_data_release(settings)
end

-- on or not, connecting again or not, bytes sent, frames lost, frames in all
local function tick()
  local output = obs.obs_frontend_get_streaming_output()
  if output ~= nil then
    say(string.format("%d %d %.0f %d %d",
      obs.obs_output_active(output) and 1 or 0, obs.obs_output_reconnecting(output) and 1 or 0,
      obs.obs_output_get_total_bytes(output), obs.obs_output_get_frames_dropped(output), obs.obs_output_get_total_frames(output)))
    if bitrate then
      keep(output)
    end
    obs.obs_output_release(output)
  end
end

function script_load(settings)
  pipe = ffi.C.CreateFileA([[\\.\pipe\]] .. obs.obs_data_get_string(settings, "pipe"), READ_WRITE, 0, nil, EXISTING, 0, nil)
  obs.timer_add(tick, 500)
end
