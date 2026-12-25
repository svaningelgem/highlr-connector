-- The app's hand in its OBS: twice a second it says how the stream goes, and does what the app asked meanwhile.
--
-- Over a pipe: OBS's own remote control listens on the network, and Windows' firewall would ask the player about that.
-- It runs while OBS makes the picture, so it never waits: only what's in the pipe already is read.

local obs, ffi = obslua, require("ffi")

ffi.cdef [[
  void *CreateFileA(const char *name, uint32_t access, uint32_t share, void *security, uint32_t create, uint32_t flags, void *template);
  int PeekNamedPipe(void *pipe, void *buffer, uint32_t size, uint32_t *read, uint32_t *there, uint32_t *left);
  int ReadFile(void *pipe, void *buffer, uint32_t size, uint32_t *read, void *overlapped);
  int WriteFile(void *pipe, const char *text, uint32_t size, uint32_t *written, void *overlapped);
]]

local READ_WRITE, EXISTING = 0xC0000000, 3
local count = ffi.new("uint32_t[1]")
local pipe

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

-- on or not, connecting again or not, bytes sent, frames lost, frames in all
local function tick()
  local output = obs.obs_frontend_get_streaming_output()
  if output ~= nil then
    say(string.format("%d %d %.0f %d %d",
      obs.obs_output_active(output) and 1 or 0, obs.obs_output_reconnecting(output) and 1 or 0,
      obs.obs_output_get_total_bytes(output), obs.obs_output_get_frames_dropped(output), obs.obs_output_get_total_frames(output)))
    obs.obs_output_release(output)
  end
  for order, about in heard():gmatch("(%a+) ?([^\n]*)\n") do
    orders[order](about)
  end
end

function script_load(settings)
  pipe = ffi.C.CreateFileA([[\\.\pipe\]] .. obs.obs_data_get_string(settings, "pipe"), READ_WRITE, 0, nil, EXISTING, 0, nil)
  obs.timer_add(tick, 500)
end
