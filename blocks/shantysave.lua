--ShantySave begin (Black Sea Shanty campaign save)
do
	local open, dir, max, date = io.open, lfs.writedir(), 262144, os.date
	local function path(slot)
		slot = tostring(slot or "mp")
		if not slot:match("^[%w_]+$") or #slot > 32 then return nil end
		return dir .. "black_sea_shanty_" .. slot .. ".txt"
	end
	ShantySave = {
		save = function(text, slot)
			local p = path(slot)
			if not p or type(text) ~= "string" or #text > max then return nil, "invalid data" end
			local f, err = open(p, "w")
			if not f then return nil, err end
			f:write(text)
			f:close()
			return true
		end,
		load = function(slot)
			local p = path(slot)
			if not p then return nil end
			local f = open(p, "r")
			if not f then return nil end
			local text = f:read(max)
			f:close()
			return text
		end,
		date = function() return date("%Y-%m-%d %H:%M") end,
	}
end
--ShantySave end
