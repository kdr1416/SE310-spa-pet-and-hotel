// @vitest-environment jsdom
import {beforeEach,afterEach,it,expect,vi} from "vitest";
import {AxiosError} from "axios";
let http,event;
beforeEach(async()=>{vi.resetModules();vi.stubEnv("VITE_USE_MOCK_API","false");http=(await import("@/services/api/httpClient")).default;localStorage.setItem("petspa_auth_token","current-token");event=vi.fn();window.addEventListener("auth:forbidden",event);http.defaults.adapter=async config=>{throw new AxiosError("forbidden","ERR_BAD_REQUEST",config,{}, {config,status:403,data:{success:false,errorCode:"FORBIDDEN"},headers:{}});};});
afterEach(()=>{window.removeEventListener("auth:forbidden",event);vi.unstubAllEnvs();localStorage.clear();});
it.each(["/admin/employees","/internal/bookings"])("emits once for protected403 %s without write replay",async route=>{await expect(http.put(route,{requestId:"key"})).rejects.toMatchObject({errorCode:"FORBIDDEN"});expect(event).toHaveBeenCalledTimes(1);});
it("skips public/me/refresh requests and stale tokens",async()=>{for(const url of ["/auth/me","/catalog"])await http.get(url).catch(()=>{});await http.get("/admin/employees",{skipSessionRefresh:true}).catch(()=>{});await http.get("/admin/employees",{headers:{Authorization:"Bearer old-token"}}).catch(()=>{});expect(event).not.toHaveBeenCalled();});
it("does not clear a new session on a late old-token401",async()=>{http.defaults.adapter=async config=>{throw new AxiosError("expired","ERR_BAD_REQUEST",config,{}, {config,status:401,data:{success:false,errorCode:"UNAUTHENTICATED"},headers:{}});};await http.get("/admin/employees",{headers:{Authorization:"Bearer old-token"}}).catch(()=>{});expect(localStorage.getItem("petspa_auth_token")).toBe("current-token");});
