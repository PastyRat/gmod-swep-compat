-- Test-only stand-ins for GMod engine globals that GMod's extension files use at load time
-- or in the functions the tests call. The real versions arrive with the Phase 4 API.
function include() end
function AddCSLuaFile() end
function istable(v) return type(v) == "table" end
function isstring(v) return type(v) == "string" end
function isnumber(v) return type(v) == "number" end
function isbool(v) return type(v) == "boolean" end
function isfunction(v) return type(v) == "function" end
function IsColor(v) return false end
function isvector(v) return false end
function isangle(v) return false end
