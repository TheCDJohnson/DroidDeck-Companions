-- Queen's Domain DS: writes the player's live state to state.json for the DroidDeck companion page.
-- Read-only: it never changes the game or its saves.
--
-- Game field names were learned from davidciglesias/queens-domain-vr; the sublevel lookup and the coin item path from
-- Skryvvara/qd-tools (MIT); the level, XP and attack power fields from zhanshuguicai/QueensDomainTrainer and
-- BadBadDev/queens-domain-badbad-mod; the item name field from Ethan0429/queens-domain-weapon-wheel.

local FAST_MS = 200       -- position and vitals
local SLOW_TICKS = 5      -- area, weapon and items: every 5th tick (1 s)
local HEARTBEAT_TICKS = 5 -- write at least this often, so the page can tell the game is still running
local COIN = "/Game/Items/Treasure/Coins/Coin.Coin"

local function log(message) print("[QueensDomainDS] " .. message .. "\n") end

local logged = {}
local function logOnce(key, message)
    if not logged[key] then logged[key] = true; log(message) end
end

-- ---- reading helpers: any field may be missing on another game version, so every read stands alone ----

local function valid(object)
    if object == nil then return false end
    local ok, result = pcall(function() return object:IsValid() end)
    return ok and result == true
end

-- The number fn returns, or nil (logged once) when it cannot be read.
local function number(key, fn)
    local ok, value = pcall(fn)
    if ok and type(value) == "number" and value == value and math.abs(value) < 1e12 then return value end
    logOnce(key, "cannot read " .. key .. ": " .. tostring(value))
    return nil
end

-- Blueprint functions hand results back through out parameters: UE4SS fills a table, keyed by parameter name.
local function outNumber(returned, ...)
    if type(returned) == "number" then return returned end
    for _, out in ipairs({ ... }) do
        for _, value in pairs(out) do
            if type(value) == "number" then return value end
        end
    end
    return nil
end

local function objectName(object)
    local ok, name = pcall(function() return object:GetFName():ToString() end)
    return ok and name or nil
end

-- The item's name as the game shows it, in the game's language; nil when it has none.
local function itemLabel(item)
    local ok, label = pcall(function() return item.Name:ToString() end)
    return ok and type(label) == "string" and label ~= "" and label or nil
end

local function sameObject(a, b)
    if a == b then return true end
    local ok, same = pcall(function() return a:GetAddress() == b:GetAddress() end)
    return ok and same
end

-- ---- JSON ----

local ESCAPES = { ['"'] = '\\"', ["\\"] = "\\\\", ["\n"] = "\\n", ["\r"] = "\\r", ["\t"] = "\\t" }
local function quote(text)
    return '"' .. text:gsub('[%c"\\]', function(c) return ESCAPES[c] or string.format("\\u%04x", c:byte()) end) .. '"'
end

local function encode(value)
    local kind = type(value)
    if kind == "number" then
        if value == math.floor(value) then return string.format("%d", value) end
        return (string.format("%.3f", value):gsub(",", "."))
    elseif kind == "boolean" then return tostring(value)
    elseif kind == "string" then return quote(value)
    elseif kind == "table" then
        local parts = {}
        if value.list then
            for _, item in ipairs(value.list) do parts[#parts + 1] = encode(item) end
            return "[" .. table.concat(parts, ",") .. "]"
        end
        local keys = {}
        for key in pairs(value) do keys[#keys + 1] = key end
        table.sort(keys)
        for _, key in ipairs(keys) do parts[#parts + 1] = quote(key) .. ":" .. encode(value[key]) end
        return "{" .. table.concat(parts, ",") .. "}"
    end
    return "null"
end

-- ---- the output file: the package installs a placeholder, so the right folder is the one that already has it ----

local statePath
local function findStatePath()
    local candidates = {}
    local ok, info = pcall(function() return debug.getinfo(1, "S").source end)
    local scripts = ok and type(info) == "string" and info:match("^@?(.*[/\\])[^/\\]*$")
    if scripts then candidates[#candidates + 1] = scripts .. "../state.json" end
    candidates[#candidates + 1] = "ue4ss/Mods/QueensDomainDS/state.json"
    candidates[#candidates + 1] = "Mods/QueensDomainDS/state.json"
    candidates[#candidates + 1] = "QueensDomain/Binaries/Win64/ue4ss/Mods/QueensDomainDS/state.json"
    for _, path in ipairs(candidates) do
        local file = io.open(path, "r")
        if file then file:close(); return path end
    end
    log("state.json not found; tried " .. table.concat(candidates, ", "))
    return nil
end

local seq, lastBody, sinceWrite = 0, nil, 0
local function publish(state)
    local body = encode(state)
    sinceWrite = sinceWrite + 1
    if body == lastBody and sinceWrite < HEARTBEAT_TICKS then return end
    local file, err = io.open(statePath, "w")
    if not file then logOnce("write", "cannot write state: " .. tostring(err)); return end
    seq = seq + 1
    file:write('{"seq":', seq, ",", body:sub(2), "\n")
    file:close()
    lastBody, sinceWrite = body, 0
end

-- ---- game state ----

local pawn, gameInstance, coin
local slow = {}

-- The sublevel (such as "500_AUT") of what the player stands on; nil while in the air.
local function sublevel(player)
    local ok, name = pcall(function()
        local base = player.BasedMovement.MovementBase
        if not valid(base) then return nil end
        local world = base:GetOwner():GetOuter():GetOuter()
        return valid(world) and objectName(world) or nil
    end)
    return ok and name or nil
end

local function itemCount(item)
    local ok, count = pcall(function()
        local out = {}
        return outNumber(gameInstance:ReadInventoryItemCount(item, out), out)
    end)
    if ok and count then return count end
    ok, count = pcall(function() return gameInstance:ReadInventoryItemCount(item) end)
    return ok and type(count) == "number" and count or nil
end

local function readItems(player)
    local items = {}
    local selected
    pcall(function() selected = gameInstance.ActiveSaveSlot.SelectedConsumable end)
    local ok, err = pcall(function()
        player.ConsumableRotationOrder:ForEach(function(_, element)
            local item = element:get()
            if not valid(item) then return end
            local count = itemCount(item)
            if count and count > 0 then
                local entry = { name = objectName(item) or "?", label = itemLabel(item), count = count }
                if valid(selected) and sameObject(item, selected) then entry.selected = true end
                items[#items + 1] = entry
            end
        end)
    end)
    if not ok then logOnce("items", "cannot read consumables: " .. tostring(err)) end
    return { list = items }
end

-- ---- levels, XP and damage ----

local PLAYER_CAP = 100
-- The XP from one player level to the next: from this level on, the first step and how much each later step adds.
local XP_STEPS = { { 2, 360, 90 }, { 8, 990, 90 }, { 11, 1350, 270 }, { 17, 3060, 360 },
    { 22, 4950, 450 }, { 27, 7290, 540 }, { 32, 10080, 630 }, { 37, 13500, 900 } }

-- The total XP at which a player level starts.
local levelStarts = { 0 }
for level = 2, PLAYER_CAP do
    local step
    for _, candidate in ipairs(XP_STEPS) do
        if candidate[1] <= level then step = candidate end
    end
    levelStarts[level] = levelStarts[level - 1] + step[2] + (level - step[1]) * step[3]
end

local function activeSave()
    for _, field in ipairs({ "BaseActiveSave", "ActiveSaveSlot" }) do
        local ok, save = pcall(function() return gameInstance[field] end)
        if ok and valid(save) then return save end
    end
    return nil
end

-- Stored levels count from 0, shown ones from 1.
local function readPlayerLevel(save)
    local stored = number("player level", function() return save.SavedPlayerLevel end)
    local total = number("player XP", function() return save.XPAmount end)
    if not stored then return end
    slow.playerLevel = stored + 1
    if slow.playerLevel >= PLAYER_CAP then slow.playerMax = true; return end
    local from, to = levelStarts[slow.playerLevel], levelStarts[slow.playerLevel + 1]
    if not total or not from then return end
    if total < from or total >= to then
        logOnce("curve", "XP " .. total .. " does not fit level " .. slow.playerLevel .. "; the XP curve may have changed")
        return
    end
    slow.playerXp, slow.playerXpMax = total - from, to - from
end

local function library(path)
    local object = StaticFindObject(path)
    if not valid(object) then error(path .. " not loaded") end
    return object
end

-- Attack power as the game's item screen shows it, with the weapon's level and the player's bonuses.
local function attackPower(player, item)
    local config = {}
    library("/Game/Blueprints/PlayerConfigGetter.Default__PlayerConfigGetter_C"):GetPlayerConfig(player, config)
    local stats = library("/Game/Player/PlayerStatsAndUtils.Default__PlayerStatsAndUtils_C")
    local total = {}
    stats:GetWeaponPrimaryAttackPower(item, player, {}, {}, total)
    -- The game multiplies single-precision numbers before rounding down.
    return math.floor(string.unpack("f", string.pack("f", total.TotalPower * config.Config.BaseDamage)))
end

local function readWeapon(player, save)
    local held, item
    pcall(function()
        held = player.CurrentInHandWeapon
        item = held.ItemData
    end)
    if not valid(item) then return end
    local weapon = { name = objectName(item) or "?", label = itemLabel(item) }
    slow.weapon = weapon
    weapon.damage = number("weapon damage", function() return attackPower(player, item) end)
    local stored = number("weapon level", function()
        local out = {}
        return outNumber(held:GetWeaponLevel(out), out)
    end)
    if not stored then return end
    weapon.level = stored + 1
    weapon.levelMax = number("max weapon level", function() return held:GetWeaponStatsData().MaxWeaponLevel end)
    if weapon.levelMax and weapon.level >= weapon.levelMax then return end
    local step = number("weapon XP per level", function() return held:GetWeaponStatsData().XPPerWeaponLevelMult * 100 end)
    local total = save and number("weapon XP", function()
        if not save.WeaponXP:Contains(item) then return 0 end -- a weapon that has not earned any yet
        local value = save.WeaponXP:Find(item)
        return type(value) == "number" and value or value:get()
    end)
    if total and step and step > 0 then
        weapon.xpMax = step
        weapon.xp = math.max(0, math.min(step, math.floor(total - stored * step)))
    end
end

local function readSlow(player)
    if not valid(gameInstance) then gameInstance = FindFirstOf("FS_GameInstance_C") end
    slow.level = sublevel(player) or slow.level
    slow.items, slow.coins, slow.weapon = nil, nil, nil
    slow.playerLevel, slow.playerMax, slow.playerXp, slow.playerXpMax = nil, nil, nil, nil
    local save = valid(gameInstance) and activeSave() or nil
    if save then readPlayerLevel(save) end
    readWeapon(player, save)
    if valid(gameInstance) then
        slow.items = readItems(player)
        if not valid(coin) then coin = StaticFindObject(COIN) end
        if valid(coin) then slow.coins = itemCount(coin) end
    end
end

local function readState(player)
    local state = { play = true, level = slow.level, weapon = slow.weapon, items = slow.items, coins = slow.coins,
        playerLevel = slow.playerLevel, playerMax = slow.playerMax, playerXp = slow.playerXp, playerXpMax = slow.playerXpMax }

    pcall(function()
        local at = player:K2_GetActorLocation()
        state.x, state.y, state.z = math.floor(at.X + 0.5), math.floor(at.Y + 0.5), math.floor(at.Z + 0.5)
        state.yaw = math.floor(player:K2_GetActorRotation().Yaw + 0.5)
    end)

    state.hp = number("health", function() return player.Health end)
    state.hpMax = number("max health", function()
        local a, b = {}, {}
        return outNumber(player:GetMaxHP(false, a, b), a, b)
    end)

    state.energy = number("energy", function() return player.EnergyChargeLogic.CurrentPowerCharge end)
    state.energyMax = number("max energy", function()
        local hud = player.HUD.StatusCluster.EnergyHUD
        local ok, clip = pcall(function() return hud.ClipSize end)
        if ok and type(clip) == "number" and clip > 0 then return clip end
        return hud.PipHolder:GetChildrenCount()
    end)

    -- The game keeps one jump charge back: CurrentCharges reads 11 when 10 can be used.
    state.jumpMax = number("max jumps", function() return player.HUD.StatusCluster.FSChargeHUD.ChargeComp.MaxChargeCount end)
    local charges = number("jumps", function() return player.HUD.StatusCluster.FSChargeHUD.ChargeComp.CurrentCharges end)
    if charges then
        state.jump = math.max(0, math.floor(charges) - 1)
        if state.jumpMax then state.jump = math.min(state.jump, state.jumpMax) end
    end
    return state
end

local tick = 0
local function update()
    tick = tick + 1
    local slowTick = tick % SLOW_TICKS == 1
    if not valid(pawn) then
        pawn = nil
        if slowTick then pawn = FindFirstOf("FS_PlayerChar_C") end -- a full object scan, so once a second at most
        if not valid(pawn) then pawn = nil; slow = {}; publish({ play = false }); return end
        slowTick = true
    end
    if slowTick then readSlow(pawn) end
    publish(readState(pawn))
end

local function safeUpdate()
    local ok, err = pcall(update)
    if not ok then logOnce("update", "update failed: " .. tostring(err)) end
end

statePath = findStatePath()
if statePath then
    if LoopInGameThreadWithDelay then
        LoopInGameThreadWithDelay(FAST_MS, safeUpdate)
    else
        LoopAsync(FAST_MS, function() ExecuteInGameThread(safeUpdate); return false end)
    end
    log("writing to " .. statePath)
end
