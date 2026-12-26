/** The site can't be built like this. The message says why. */
export class Refused extends Error {
  override name = "Refused";
}
