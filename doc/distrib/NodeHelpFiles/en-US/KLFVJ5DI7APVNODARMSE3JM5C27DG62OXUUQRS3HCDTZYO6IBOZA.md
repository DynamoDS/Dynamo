<!--- Autodesk.DesignScript.Geometry.CoordinateSystem.ByOriginVectors(origin, xAxis, yAxis, zAxis) --->
<!--- KLFVJ5DI7APVNODARMSE3JM5C27DG62OXUUQRS3HCDTZYO6IBOZA --->
## In Depth
`CoordinateSystem.ByOriginVectors (origin, xAxis, yAxis, zAxis)` returns a new CoordinateSystem at the input origin point, using the input X and Y axes. The zAxis input is ignored. Input vectors are normalized. 

In the example below, the CoordinateSystem is placed at an origin with new vectors for the X and Y axes (the zAxis input is left unconnected). The result is a CoordinateSystem rotated relative to the WCS.

___
## Example File

![ByOriginVectors (origin, xAxis, yAxis, zAxis)](./KLFVJ5DI7APVNODARMSE3JM5C27DG62OXUUQRS3HCDTZYO6IBOZA_img.jpg)

