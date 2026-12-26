# Track Test

Choose **Track Test** on Home for the supplied chassis. To bring a car from External Aero, first load it in the wind tunnel and check the model scale. Run the tunnel until you have a drag estimate, then open the **Track Test** ribbon tab. Exit returns to the previous study. Track controls only change the driving session.

## Drive and compare

* Hold **W** for power, **S** to brake and **A** or **D** to steer. Arrow keys work too. The car stops at zero speed.
* Press **G** to run the guided driver. It aims ahead along the centreline and uses throttle and brakes to approach the selected speed. It can miss a bend. A driving input returns control to you.
* Use **C** for a heading-up overhead view, **P** to pause, **R** for a fresh start with the current settings and **Esc** to exit. A run ends beyond the runoff area.
* Try a guided lap at 74 km/h. Increase the guide target on a new run and compare the edge margin, lateral acceleration and grip usage as you approach the first tight bend. Reset between runs and keep other inputs equal. A negative margin means a wheel centre has crossed the white line. An excursion or a vehicle edit during the lap excludes the time from the best lap.
* **Save CSV** writes up to one hour of session history at 10 samples per simulated second to the displayed path. Reset starts a new run number. Save before exiting. Time and lap numbers restart on reset. Position and speed use metres and seconds. Positive lateral acceleration and steering point right. Distance is station along the circuit. Grip demand above 1 indicates saturation.

## What the numbers mean

The simulation integrates a planar bicycle model at 120 Hz. Front and rear slip angles generate lateral forces. Both axles share the drive and braking effort equally. A friction circle limits combined forces, with reduced grip beyond the track edge. Dynamic pressure uses the car's horizontal speed in still air. Drag equals dynamic pressure times CdA. Downforce equals dynamic pressure times the signed downforce area, positive downward. Engine power times drivetrain efficiency provides wheel power with a finite launch force. The grip dot represents acceleration relative to nominal on-track grip. The bar shows tyre demand limited to 100%.

A tunnel session copies mass, engine power, efficiency, rolling resistance, wheelbase, track width if supplied, air density and the available CdA estimate. A sampled CdA still depends on tunnel settings and mesh quality. The drag area stays fixed until edited. Grip and downforce area start as assumptions. Imported rigid meshes are fitted to a five-metre visual length. Use **Flip body** for a reversed nose. Visual size does not determine wheelbase, downforce or grip. The test chassis has animated wheels. An imported body stays rigid.

This is a handling experiment. It has no live CFD coupling, engine map, gearing, suspension, individual tyre loads, wind gusts, barrier impacts or validated tyre curves. Use controlled comparisons within the model. Real vehicle limits require measured data and independent validation.
