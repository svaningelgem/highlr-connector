-- The app's hand in its OBS: twice a second it says how the stream goes, and does what the app asked meanwhile; 20 times a second it says how
-- loud the microphone is on the stream.
--
-- Over a pipe: OBS's own remote control listens on the network, and Windows' firewall would ask the player about that.
-- It runs while OBS makes the picture, so it never waits: only what's in the pipe already is read.

local obs, ffi = obslua, require("ffi")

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
local libobs = ffi.load("obs")
local audio, loudest, frames = ffi.new("audio_mix"), 0, 0
local count = ffi.new("uint32_t[1]")
local pipe
local quality, times -- the picture's quality asked for during the stream (kbit/s), and how often OBS is still to hear it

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

-- a source's settings changed, or its filter's
local function change(name, filter, set, key, value)
  local source = obs.obs_get_source_by_name(name)
  local target = filter and obs.obs_source_get_filter_by_name(source, filter) or source
  local settings = obs.obs_data_create()
  set(settings, key, value)
  obs.obs_source_update(target, settings)
  obs.obs_data_release(settings)
  if filter then
    obs.obs_source_release(target)
  end
  obs.obs_source_release(source)
end

local orders = {
  stop = function()
    obs.obs_frontend_streaming_stop()
  end,
  gain = function(db)
    change("Mic", "Gain", obs.obs_data_set_double, "db", tonumber(db))
  end,
  quieter = function(db)
    change("Game sound", "Gain", obs.obs_data_set_double, "db", -tonumber(db))
  end,
  mic = function(id)
    change("Mic", nil, obs.obs_data_set_string, "device_id", id)
  end,
  muted = function(yes)
    local source = obs.obs_get_source_by_name("Mic")
    obs.obs_source_set_muted(source, yes == "1")
    obs.obs_source_release(source)
  end,
  -- what evens out the voice: only there while it's wanted, between its gain and what holds it back
  even = function(filters)
    local mic = obs.obs_get_source_by_name("Mic")
    for _, name in ipairs({"Room", "Whisper", "Scream"}) do
      local filter = obs.obs_source_get_filter_by_name(mic, name)
      if filter ~= nil then
        obs.obs_source_filter_remove(mic, filter)
        obs.obs_source_release(filter)
      end
    end
    for name, kind, set in filters:gmatch("(%a+) ([%a_]+) (%b{})") do
      local settings = obs.obs_data_create_from_json(set)
      local filter = obs.obs_source_create_private(kind, name, settings)
      obs.obs_source_filter_add(mic, filter)
      obs.obs_source_filter_set_order(mic, filter, obs.OBS_ORDER_MOVE_UP) -- a new one comes last
      obs.obs_source_release(filter)
      obs.obs_data_release(settings)
    end
    obs.obs_source_release(mic)
  end,
  quality = function(kbps)
    quality, times = tonumber(kbps), 2 -- AMD's encoder lets the first time go by
  end,
  cursor = function(shown)
    change("Game", nil, obs.obs_data_set_bool, "capture_cursor", shown == "1")
  end,
  window = function(window)
    change("Game", nil, obs.obs_data_set_string, "window", window)
    change("Game sound", nil, obs.obs_data_set_string, "window", window)
  end,
  -- it's only there while it's wanted: what isn't in the scene can't be heard
  discord = function(window)
    local shown = obs.obs_frontend_get_current_scene()
    local scene = obs.obs_scene_from_source(shown)
    local there = obs.obs_scene_find_source(scene, "Discord")
    if there ~= nil then
      obs.obs_sceneitem_remove(there)
    end
    if window ~= "" then
      local settings = obs.obs_data_create()
      obs.obs_data_set_string(settings, "window", window)
      obs.obs_data_set_int(settings, "priority", 2) -- by its program
      local source = obs.obs_source_create("wasapi_process_output_capture", "Discord", settings, nil)
      obs.obs_scene_add(scene, source)
      obs.obs_source_release(source)
      obs.obs_data_release(settings)
    end
    obs.obs_source_release(shown)
  end,
}

-- OBS lowers the quality by itself while the line can't keep up, then goes back to the one the stream began with: not over what was asked since
local function keep(output)
  local encoder = obs.obs_output_get_video_encoder(output)
  local settings = obs.obs_encoder_get_settings(encoder)
  if times > 0 or obs.obs_data_get_int(settings, "bitrate") > quality then
    obs.obs_data_set_int(settings, "bitrate", quality)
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
    if quality then
      keep(output)
    end
    obs.obs_output_release(output)
  end
  for order, about in heard():gmatch("(%a+) ?([^\n]*)\n") do
    orders[order](about)
  end
end

-- with every frame, so none of the sound is missed: it comes in pieces that last longer. Said in hundred thousandths of what's as loud as can be
function script_tick()
  local mic = libobs.obs_get_source_by_name("Mic")
  if mic ~= nil then
    if not (libobs.obs_source_audio_pending(mic) or libobs.obs_source_muted(mic)) then
      libobs.obs_source_get_audio_mix(mic, audio)
      for channel = 0, STEREO - 1 do
        local samples = audio.samples[0][channel]
        for i = 0, SAMPLES - 1 do
          loudest = math.max(loudest, math.abs(samples[i]))
        end
      end
    end
    libobs.obs_source_release(mic)
  end
  frames = frames + 1
  if frames == 3 then
    say(string.format("mic %d", loudest * 100000))
    loudest, frames = 0, 0
  end
end

function script_load(settings)
  pipe = ffi.C.CreateFileA([[\\.\pipe\]] .. obs.obs_data_get_string(settings, "pipe"), READ_WRITE, 0, nil, EXISTING, 0, nil)
  obs.timer_add(tick, 500)
end
