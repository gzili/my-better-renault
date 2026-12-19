import { createLucideIcon } from "lucide-react";

/**
 * The car-style fan Lucide lacks: "Mode Fan 2" from Google's Material Symbols (Outlined, fill 1,
 * weight 400, 24 px), https://fonts.google.com/icons. Copyright Google LLC, Apache License 2.0
 * (https://www.apache.org/licenses/LICENSE-2.0). Changed: wrapped as a Lucide
 * icon, and only the outer contour kept (the original's inner ones leave hairline seams in the fill).
 */
export const ModeFan2 = createLucideIcon({
  name: "mode-fan-2",
  size: 24,
  node: [
    [
      "path",
      {
        // A filled shape, unlike Lucide's stroked ones.
        fill: "currentColor",
        stroke: "none",
        d: "M18.6,16.8q0,1.35-0.68,2.49T16.1,21.1l-0.9,0.52q-0.35,0.2-0.71,0.3t-0.76,0.1q-0.58,0-1.09-0.2t-0.94-0.6q-0.72-0.68-0.86-1.65t0.29-1.88l0.38-0.77q0.1-0.18 0.18-0.34q0.07-0.16 0.13-0.36q0.05-0.08 0-0.15t-0.13-0.13t-0.15-0.01T11.4,16.05q-0.28,0.57-0.69,1.05T9.75,17.88Q9.18,18.23 8.53,18.4Q7.88,18.58 7.2,18.58q-1.35,0-2.5-0.65Q3.55,17.27 2.9,16.1L2.38,15.2q-0.2-0.32-0.3-0.7t-0.1-0.75q0-0.58 0.21-1.08t0.59-0.92q0.67-0.73 1.66-0.89T6.3,11.15l0.77,0.38q0.17,0.1 0.34,0.18t0.36,0.13q0.1,0.03 0.16-0.03t0.11-0.13t0.01-0.15T7.95,11.4Q6.73,10.88 6.06,9.73T5.4,7.22q0-1.35 0.67-2.5T7.9,2.9L8.8,2.4Q9.15,2.2 9.53,2.1T10.3,2q0.57,0 1.07,0.2T12.3,2.8Q13,3.5 13.15,4.47t-0.3,1.85L12.48,7.1Q12.4,7.27 12.31,7.44T12.18,7.8Q12.15,7.88 12.2,7.94t0.13,0.11q0.07,0.03 0.15,0t0.13-0.1q0.57-1.2 1.71-1.86q1.14-0.66 2.46-0.66q1.35,0 2.51,0.65T21.1,7.9l0.5,0.9q0.2,0.35 0.29,0.71t0.09,0.74q0,0.57-0.2,1.09t-0.6,0.94Q20.53,13 19.54,13.15t-1.86-0.3L16.9,12.48q-0.18-0.08-0.34-0.15T16.2,12.2q-0.07-0.05-0.14,0t-0.11,0.13q-0.03,0.07 0,0.15t0.1,0.13q1.23,0.55 1.89,1.7t0.66,2.5Z",
        key: "mode-fan-2",
      },
    ],
  ],
});
