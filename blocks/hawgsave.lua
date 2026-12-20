--HawgSave begin (Tankbuster Tuesday campaign save)
do
	local open, path, max, date = io.open, lfs.writedir() .. "tankbuster_save.txt", 65536, os.date
	HawgSave = {
		save = function(text)
			if type(text) ~= "string" or #text > max then return nil, "invalid data" end
			local f, err = open(path, "w")
			if not f then return nil, err end
			f:write(text)
			f:close()
			return true
		end,
		load = function()
			local f = open(path, "r")
			if not f then return nil end
			local text = f:read(max)
			f:close()
			return text
		end,
		date = function() return date("%Y-%m-%d %H:%M") end,
	}
end
--HawgSave end
