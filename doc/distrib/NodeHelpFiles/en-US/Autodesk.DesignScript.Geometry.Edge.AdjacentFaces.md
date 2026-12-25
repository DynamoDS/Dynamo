## In Depth
Edge.AdjacentFaces returns the Faces that meet at the input Edge. In the example below, we extrude a hexagon into a solid, get its edges with Topology.Edges, and pick one edge with List.GetItemAtIndex. Edge.AdjacentFaces returns the two Faces on either side of that edge, which are shown as Surfaces with Face.SurfaceGeometry. Changing the index picks a different edge.
___
## Example File

![AdjacentFaces](./Autodesk.DesignScript.Geometry.Edge.AdjacentFaces_img.jpg)

