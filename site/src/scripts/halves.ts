// Which half comes first. Nothing is sent anywhere: the browser is only asked what it runs on.
import { deviceOf } from "./device.ts";

const device = deviceOf(navigator.userAgent, navigator.maxTouchPoints);
const known = device === "pc" || device === "ipad";
const halves = document.getElementById("halves")!;
const half = (name: string) => halves.querySelector(`[data-for=${name}]`)!;

if (device === "ipad") halves.prepend(half("ipad"));
if (known) half(device).classList.add("here");
document.getElementById("get")!.classList.add(known ? "known" : "lacking");
